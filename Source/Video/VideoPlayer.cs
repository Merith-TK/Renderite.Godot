using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using Orientation = Renderite.Godot.Source.Video.LibVlc.Orientation;

namespace Renderite.Godot.Source.Video;

/// <summary>
/// Plays one video with libVLC and keeps it where the host's playback is. Everything that VLC may take its time for happens on a
/// thread of its own, and nothing in here uses godot
/// </summary>
public sealed unsafe class VideoPlayer : IDisposable
{
    private const int Attempts = 5;
    private const double LoadTimeout = 10;
    /// <summary>
    /// In seconds. Smaller errors are corrected by playing a bit faster or slower
    /// </summary>
    private const double SeekError = 0.3;
    private const double MaxUpdateAge = 0.3;
    private const double StartRateCorrection = 0.08;
    private const double StopRateCorrection = 0.02;
    /// <summary>
    /// How long it takes from starting until the first picture, for files
    /// </summary>
    private const double StartDelay = 0.05;

    private readonly string _folder;
    private readonly string _source;
    private readonly string _additionalSource;
    private readonly int _sampleRate;
    private readonly Action<VideoPlayer> _loaded;
    private readonly Action<string> _log;

    private readonly AutoResetEvent _wake = new(false);
    private volatile bool _disposed;
    private readonly ManualResetEventSlim _finished = new(false);
    private GCHandle _handle;
    private IntPtr _media;
    private IntPtr _player;

    private volatile VideoFrames _frames;
    private VideoFrames _decoderFrames;
    private volatile bool _displayed;
    private volatile VideoAudioOutput _audio;
    private readonly object _audioLock = new();
    private int _audioTrack = -1;

    /// <summary>
    /// The newest pictures, a new object if the size changes. null if there are none
    /// </summary>
    public VideoFrames Frames => _frames;
    public int SampleRate => _sampleRate;
    public int Width => _frames?.Width ?? 0;
    public int Height => _frames?.Height ?? 0;
    /// <summary>
    /// In seconds, infinite for streams
    /// </summary>
    public double Length { get; private set; }
    /// <summary>
    /// What VLC turned the picture by, because the file says so
    /// </summary>
    public Orientation Orientation { get; private set; }
    /// <summary>
    /// Id and name, the first one means no sound
    /// </summary>
    public List<(int id, string name)> AudioTracks { get; private set; } = [];

    private readonly object _clockErrorLock = new();
    private float? _clockError;
    /// <summary>
    /// How far the video is ahead of the host in seconds, if that was measured since the last call
    /// </summary>
    public float? TakeClockError()
    {
        lock (_clockErrorLock)
        {
            var error = _clockError;
            _clockError = null;
            return error;
        }
    }

    /// <param name="folder">Where libVLC is</param>
    /// <param name="additionalSource">Has the sound if it's separate, can be null</param>
    /// <param name="loaded">Called on another thread when the first picture is there. Never called if the video can't be played</param>
    public VideoPlayer(string folder, string source, string additionalSource, int sampleRate, Action<VideoPlayer> loaded, Action<string> log)
    {
        _folder = folder;
        _source = source;
        _additionalSource = additionalSource;
        _sampleRate = sampleRate > 0 ? sampleRate : 48000;
        _loaded = loaded;
        _log = log;
        new Thread(Run) { IsBackground = true, Name = "Video player" }.Start();
    }

    #region Host

    private struct Target
    {
        public double Position;
        public long Time;
        public bool Play;
        public bool Loop;
    }
    private readonly object _targetLock = new();
    private Target _target;
    private bool _hasTarget;
    private bool _hasJumped;
    private Target _speedStart;
    private double _speed = 1;
    private double _measuredSpeed = 1;
    private int _sameSpeeds;

    /// <summary>
    /// Where the host's playback is
    /// </summary>
    public void Update(double position, bool play, bool loop)
    {
        lock (_targetLock)
        {
            var last = _target;
            _target = new Target { Position = position, Time = Stopwatch.GetTimestamp(), Play = play, Loop = loop };
            var jumped = _hasTarget && play && last.Play && IsJump(last, _target);
            _hasJumped |= jumped;
            if (!_hasTarget || !play || !last.Play || jumped) _speedStart = _target;
            else MeasureSpeed();
            _hasTarget = true;
            if (play == last.Play) return;
        }
        _wake.Set();
    }
    /// <summary>
    /// The host doesn't say how fast it plays, so this looks at how the position changes
    /// </summary>
    private void MeasureSpeed()
    {
        var elapsed = Seconds(_target.Time - _speedStart.Time);
        if (elapsed < 0.25) return;
        var speed = (_target.Position - _speedStart.Position) / elapsed;
        speed = Math.Abs(speed - 1) < 0.03 ? 1 : Math.Round(speed * 50) / 50;
        _speedStart = _target;
        //updates come late when the host or renderer hangs for a moment, which looks like another speed too
        _sameSpeeds = Math.Abs(speed - _measuredSpeed) < 0.03 ? _sameSpeeds + 1 : 1;
        _measuredSpeed = speed;
        if (_sameSpeeds >= 3) _speed = speed;
    }
    private bool IsJump(in Target from, in Target to)
    {
        var expected = Seconds(to.Time - from.Time) * _speed;
        return Math.Abs(to.Position - from.Position - expected) > 0.25;
    }

    /// <summary>
    /// Starts to send the sound of a track to the host
    /// </summary>
    /// <param name="track">Index in AudioTracks</param>
    public void StartAudio(int track, string queueName, int queueCapacity)
    {
        lock (_audioLock)
        {
            if (_disposed) return;
            _audio?.Dispose();
            _audio = null;
            try
            {
                _audio = new VideoAudioOutput(queueName, queueCapacity, _sampleRate, _log);
            }
            catch (Exception ex) //this is on a messaging thread, which has to go on
            {
                _log($"A video has no sound: {ex.Message}");
                return;
            }
        }
        _audioTrack = track;
        _wake.Set();
    }

    public void Dispose()
    {
        lock (_audioLock)
        {
            _disposed = true;
            _audio?.Dispose();
            _audio = null;
        }
        _wake.Set();
    }
    /// <summary>
    /// Waits until VLC doesn't use anything of this player anymore. Returns false if that takes longer
    /// </summary>
    public bool WaitUntilFinished(TimeSpan timeout) => _finished.Wait(timeout);

    #endregion

    #region Player thread

    private static double Seconds(long ticks) => ticks / (double)Stopwatch.Frequency;
    private static double Now => Seconds(Stopwatch.GetTimestamp());

    private void Run()
    {
        try
        {
            if (LibVlc.GetInstance(_folder, _log) == IntPtr.Zero) return;
            _handle = GCHandle.Alloc(this);
            _player = LibVlc.PlayerNew(LibVlc.GetInstance(_folder, _log));
            if (_player == IntPtr.Zero)
            {
                _log($"libVLC can't create a player: {LibVlc.LastError()}");
                return;
            }
            var user = GCHandle.ToIntPtr(_handle);
            LibVlc.VideoSetCallbacks(_player, &OnLock, IntPtr.Zero, &OnDisplay, user);
            LibVlc.VideoSetFormatCallbacks(_player, &OnFormat, IntPtr.Zero);
            LibVlc.AudioSetCallbacks(_player, &OnPlay, &OnPause, &OnResume, &OnFlush, IntPtr.Zero, user);
            LibVlc.SetAudioFormat(_player, _sampleRate);

            if (!Load() || _disposed) return;
            _loaded(this);
            while (!_disposed)
            {
                _wake.WaitOne(10);
                if (!_disposed) Step();
            }
        }
        catch (Exception ex)
        {
            _log($"Video player failed: {ex}");
        }
        finally
        {
            if (_player != IntPtr.Zero)
            {
                LibVlc.Stop(_player);
                LibVlc.PlayerRelease(_player);
            }
            if (_media != IntPtr.Zero) LibVlc.MediaRelease(_media);
            _decoderFrames?.Close();
            if (_handle.IsAllocated) _handle.Free();
            Dispose();
            _finished.Set();
        }
    }

    private bool Load()
    {
        for (var attempt = 1; attempt <= Attempts && !_disposed; attempt++)
        {
            //frames that are still in the decoder get lost at the end of a video, about as many as it has threads. so start with few
            Open(0, 2);
            var start = Now;
            var error = "no picture after 10 seconds";
            while (Now - start < LoadTimeout && !_disposed)
            {
                Thread.Sleep(5);
                var state = LibVlc.GetState(_player);
                if (state is LibVlc.State.Error or LibVlc.State.Ended && !_displayed)
                {
                    error = LibVlc.LastMessage ?? state.ToString();
                    break;
                }
                if (state is not (LibVlc.State.Playing or LibVlc.State.Ended) || !LibVlc.GetVideoTrack(_media, out var hasVideo, out var orientation)) continue;
                if (hasVideo && !_displayed) continue;

                AudioTracks = LibVlc.GetAudioTracks(_player);
                Orientation = orientation;
                var length = LibVlc.GetLength(_player);
                Length = length > 0 ? length / 1000.0 : double.PositiveInfinity;
                //too much for so few threads
                if (Width * Height > 1920 * 1200 && !double.IsPositiveInfinity(Length)) Open(0, 0);
                return true;
            }
            _log($"Couldn't load video (attempt {attempt} of {Attempts}): {error}");
            LibVlc.Stop(_player);
            _wake.WaitOne(TimeSpan.FromSeconds(_disposed ? 0 : attempt));
        }
        return false;
    }

    private int _threads;
    private void Open(double position, int threads)
    {
        _threads = threads;
        var media = LibVlc.CreateMedia(_source);
        //the same as in unity
        LibVlc.AddOption(media, ":file-caching=300");
        LibVlc.AddOption(media, ":live-caching=300");
        LibVlc.AddOption(media, ":disc-caching=300");
        LibVlc.AddOption(media, ":network-caching=300");
        LibVlc.AddOption(media, ":clock-jitter=5000");
        LibVlc.AddOption(media, ":avcodec-hw=none");
        LibVlc.AddOption(media, ":no-spu"); //subtitles
        LibVlc.AddOption(media, $":avcodec-threads={threads}");
        if (position > 0) LibVlc.AddOption(media, System.FormattableString.Invariant($":start-time={position:0.000}"));
        if (!string.IsNullOrEmpty(_additionalSource)) LibVlc.AddAudioSource(media, _additionalSource);

        LibVlc.Stop(_player); //needed after the end too
        _audio?.Flush();
        LibVlc.PlayerSetMedia(_player, media);
        if (_media != IntPtr.Zero) LibVlc.MediaRelease(_media);
        _media = media;
        _displayed = false;
        _currentTrack = null;
        _rate = 1;
        LibVlc.SetRate(_player, 1);
        LibVlc.Play(_player);
        _reportedTime = -1;
        SetPosition(position);
        _lastPositionTime += StartDelay;
        _soughtWhilePaused = false;
        _openedAt = Now;
    }

    private int? _currentTrack;
    private float _rate = 1;
    private double _openedAt;
    private double _nextSeek;
    private double _seekCooldown = 1;
    private bool _soughtWhilePaused;
    private double _lastSeek = double.NegativeInfinity;
    /// <summary>
    /// How much later the video is after a seek than it should be, for sources where that takes long
    /// </summary>
    private double _seekDelay;

    private long _reportedTime;
    private double _lastPosition;
    private double _lastPositionTime;
    /// <summary>
    /// VLC only updates the time a few times per second
    /// </summary>
    private double GetPosition(bool moving)
    {
        var time = LibVlc.GetTime(_player);
        if (time >= 0 && time != _reportedTime)
        {
            _reportedTime = time;
            SetPosition(time / 1000.0);
        }
        //doesn't go on forever, because it could be waiting for data
        return _lastPosition + (moving ? Math.Clamp(Now - _lastPositionTime, 0, 1) * _rate : 0);
    }
    private void SetPosition(double position)
    {
        _lastPosition = position;
        _lastPositionTime = Now;
    }

    /// <summary>
    /// Brings the video closer to the host's playback
    /// </summary>
    private void Step()
    {
        Target target;
        double speed;
        lock (_targetLock)
        {
            if (!_hasTarget) return;
            if (_hasJumped) (_nextSeek, _seekCooldown, _lastSeek, _hasJumped) = (0, 1, double.NegativeInfinity, false);
            target = _target;
            speed = _speed;
        }
        var state = LibVlc.GetState(_player);
        if (state is LibVlc.State.Opening or LibVlc.State.Buffering or LibVlc.State.NothingSpecial && Now - _openedAt < LoadTimeout) return;
        var stopped = state is LibVlc.State.Ended or LibVlc.State.Stopped or LibVlc.State.Error or LibVlc.State.NothingSpecial;

        if (!stopped) SelectAudioTrack();
        if (_audio is { } audio) audio.Paused = !target.Play;

        if (double.IsPositiveInfinity(Length))
        {
            //it wouldn't be live anymore after a pause, so only the sound stops. unity does the same
            if (stopped && target.Play && Now - _openedAt > 2) Open(0, _threads);
            return;
        }

        //the host or renderer hangs. it usually goes on as if nothing happened, so the video should too
        if (target.Play && Seconds(Stopwatch.GetTimestamp() - target.Time) > MaxUpdateAge)
        {
            _lastSeek = double.NegativeInfinity;
            return;
        }

        var position = target.Position + (target.Play ? Seconds(Stopwatch.GetTimestamp() - target.Time) * speed : 0);
        position = target.Loop ? Modulo(position, Length) : Math.Clamp(position, 0, Length);
        //backwards doesn't work, but showing single pictures does
        var play = target.Play && speed > 0.05;

        if (stopped)
        {
            //some files end earlier than they say
            if (Now - _openedAt < (position < 0.3 ? 0.2 : 2)) return;
            var remaining = Length - position;
            if (target.Loop && remaining < 0.3)
            {
                //shows the last picture until the host starts again too
                if (play && remaining < StartDelay) Open(0, _threads);
                return;
            }
            if (remaining < 0.1) return;
            Open(position < 0.3 ? 0 : position + StartDelay, _threads);
            return;
        }

        var current = GetPosition(state == LibVlc.State.Playing);
        var error = current - position;
        if (target.Loop && Math.Abs(error) > Length / 2) error -= Math.Sign(error) * Length;
        lock (_clockErrorLock) _clockError = (float)error;

        if (!play)
        {
            if (!_displayed && Width > 0) return; //something to look at first
            if (state == LibVlc.State.Playing)
            {
                LibVlc.SetPause(_player, 1);
                SetPosition(current);
            }
            else if (Math.Abs(error) > 0.05 && Now > _nextSeek && position < Length - 0.1)
            {
                Seek(position, 0.1);
                _soughtWhilePaused = true;
            }
            return;
        }

        if (state == LibVlc.State.Paused)
        {
            //VLC goes back to the last keyframe when it seeks during a pause
            if (Math.Abs(error) > 0.05 || _soughtWhilePaused) Seek(position, 1);
            LibVlc.SetPause(_player, 0);
            SetPosition(_lastPosition);
            _soughtWhilePaused = false;
            return;
        }

        if (Now - _lastSeek > 1 && !double.IsNegativeInfinity(_lastSeek))
        {
            //what's left after a seek. files only take milliseconds
            if (Math.Abs(error) > 0.2 && _source.Contains("://")) _seekDelay = Math.Clamp(_seekDelay - error, 0, 5);
            _lastSeek = double.NegativeInfinity;
        }
        if (Math.Abs(error) > (speed == 1 && _rate is > 0.9f and < 1.1f ? SeekError : 2)) //VLC shows nothing for a while after a seek at other speeds
        {
            if (Now < _nextSeek) return;
            Seek(position + _seekDelay, _seekCooldown);
            _seekCooldown = Math.Min(_seekCooldown * 2, 16); //if it can't seek or can't keep up, don't make it worse
            return;
        }
        if (Math.Abs(error) < 0.2) _seekCooldown = 1;

        var correcting = Math.Abs(_rate - speed) > 0.001;
        var rate = speed;
        if (Math.Abs(error) > (correcting ? StopRateCorrection : StartRateCorrection)) rate = speed * (1 - Math.Sign(error) * (Math.Abs(error) > SeekError ? 0.2 : 0.05));
        if (Math.Abs(rate - _rate) > 0.001)
        {
            SetPosition(current);
            _rate = (float)rate;
            LibVlc.SetRate(_player, _rate);
        }
    }
    private static double Modulo(double value, double length) => value - Math.Floor(value / length) * length;

    private void Seek(double position, double cooldown)
    {
        position = Math.Clamp(position, 0, Length);
        _audio?.Flush();
        LibVlc.SetTime(_player, (long)(position * 1000));
        _reportedTime = LibVlc.GetTime(_player);
        SetPosition(position);
        _lastSeek = Now;
        _nextSeek = Now + cooldown;
    }

    private void SelectAudioTrack()
    {
        if (_audioTrack < 0 || _audioTrack >= AudioTracks.Count || _currentTrack == _audioTrack) return;
        //VLC starts with the first one
        if (_currentTrack is not null || _audioTrack != 1) LibVlc.AudioSetTrack(_player, AudioTracks[_audioTrack].id);
        _currentTrack = _audioTrack;
    }

    #endregion

    #region Called by VLC, on its own threads. An exception would end the process, and calling VLC could make it hang

    private static VideoPlayer Get(IntPtr user) => (VideoPlayer)GCHandle.FromIntPtr(user).Target;

    /// <summary>
    /// Also called when the size of a stream changes
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static uint OnFormat(IntPtr* user, byte* chroma, uint* width, uint* height, uint* pitches, uint* lines)
    {
        var player = Get(*user);
        var fullRange = chroma[0] == 'J';
        //these point into VLC's own description of the format: width, height and offset including the borders that aren't shown,
        //and then the size without them. VLC would stretch the picture if the borders were included here
        uint visibleWidth = *width, visibleHeight = *height;
        if (height == width + 1 && width[4] is > 0 && width[5] > 0 && width[4] <= *width && width[5] <= *height)
        {
            visibleWidth = width[4];
            visibleHeight = width[5];
        }
        if (visibleWidth > 16384 || visibleHeight > 16384) return 0;

        var frames = player._decoderFrames;
        if (frames is null || frames.Width != visibleWidth || frames.Height != visibleHeight || frames.FullRange != fullRange)
        {
            try
            {
                frames = new VideoFrames((int)visibleWidth, (int)visibleHeight, fullRange);
            }
            catch (OutOfMemoryException)
            {
                return 0;
            }
            player._decoderFrames?.Close();
            player._decoderFrames = frames;
        }
        "I420"u8.CopyTo(new Span<byte>(chroma, 4));
        if (fullRange) chroma[0] = (byte)'J';
        *width = visibleWidth;
        *height = visibleHeight;
        pitches[0] = (uint)frames.Pitch;
        pitches[1] = pitches[2] = (uint)frames.ChromaPitch;
        lines[0] = (uint)frames.Height;
        lines[1] = lines[2] = (uint)frames.ChromaHeight;
        return 1;
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static IntPtr OnLock(IntPtr user, IntPtr* planes)
    {
        Get(user)._decoderFrames.GetPlanes(planes);
        return IntPtr.Zero;
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnDisplay(IntPtr user, IntPtr picture)
    {
        var player = Get(user);
        player._decoderFrames.Publish();
        player._frames = player._decoderFrames;
        player._displayed = true;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnPlay(IntPtr user, IntPtr samples, uint count, long time) => Get(user)._audio?.Write((short*)samples, (int)count, time);
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnPause(IntPtr user, long time)
    {
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnResume(IntPtr user, long time)
    {
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnFlush(IntPtr user, long time) => Get(user)._audio?.Flush();

    #endregion
}
