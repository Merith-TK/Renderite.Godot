using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Renderite.Godot.Source.Video;

/// <summary>
/// The part of libVLC 3 that VideoPlayer needs. Uses the library that comes with Resonite's unity renderer, so it's loaded at
/// runtime and may be missing
/// </summary>
public static unsafe partial class LibVlc
{
    public enum State
    {
        NothingSpecial,
        Opening,
        Buffering,
        Playing,
        Paused,
        Stopped,
        Ended,
        Error,
    }
    public const int SlaveTypeAudio = 1;

    private static readonly object Lock = new();
    private static IntPtr _library;
    private static bool _loaded;
    private static IntPtr _instance;

    /// <summary>
    /// The libVLC instance that all players share, or 0 if it can't be used. The first call takes about a second, because VLC
    /// looks at all of its plugins
    /// </summary>
    /// <param name="folder">Contains libvlc.dll, libvlccore.dll and the plugins</param>
    public static IntPtr GetInstance(string folder, Action<string> log)
    {
        lock (Lock)
        {
            if (_loaded) return _instance;
            _loaded = true;
            if (!OperatingSystem.IsWindows())
            {
                log("Videos are only supported on Windows for now, they won't play");
                return IntPtr.Zero;
            }
            try
            {
                //libvlc.dll needs this one, and only finds it in another folder when it's loaded already
                NativeLibrary.Load(Path.Combine(folder, "libvlccore.dll"));
                _library = NativeLibrary.Load(Path.Combine(folder, "libvlc.dll"));
                Bind();
                _instance = CreateInstance(
                    //same as in unity
                    "--audio-resampler=speex_resampler", "--src-converter-type=0", "--speex-resampler-quality=10",
                    //nothing that's drawn into the picture or uses the user's settings
                    "--no-video-title-show", "--no-osd", "--no-sub-autodetect-file", "--no-snapshot-preview", "--no-stats");
                if (_instance != IntPtr.Zero) _logSet(_instance, &OnLog, IntPtr.Zero);
                log(_instance == IntPtr.Zero ? $"libVLC didn't start, videos won't play: {LastError()}" : $"Loaded libVLC {Text(_getVersion())}");
            }
            catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
            {
                log($"libVLC can't be used, videos won't play: {ex.Message}");
            }
            return _instance;
        }
    }

    private static IntPtr CreateInstance(params string[] arguments)
    {
        var strings = new List<IntPtr>();
        foreach (var argument in arguments) strings.Add(Marshal.StringToCoTaskMemUTF8(argument));
        try
        {
            fixed (IntPtr* pointers = strings.ToArray()) return _new(strings.Count, pointers);
        }
        finally
        {
            foreach (var pointer in strings) Marshal.FreeCoTaskMem(pointer);
        }
    }

    private static void Bind()
    {
        _new = (delegate* unmanaged[Cdecl]<int, IntPtr*, IntPtr>)Export("libvlc_new");
        _getVersion = (delegate* unmanaged[Cdecl]<IntPtr>)Export("libvlc_get_version");
        _errmsg = (delegate* unmanaged[Cdecl]<IntPtr>)Export("libvlc_errmsg");
        _logSet = (delegate* unmanaged[Cdecl]<IntPtr, delegate* unmanaged[Cdecl]<IntPtr, int, IntPtr, IntPtr, IntPtr, void>, IntPtr, void>)Export("libvlc_log_set");
        Clock = (delegate* unmanaged[Cdecl]<long>)Export("libvlc_clock");
        _mediaNewLocation = (delegate* unmanaged[Cdecl]<IntPtr, byte*, IntPtr>)Export("libvlc_media_new_location");
        _mediaNewPath = (delegate* unmanaged[Cdecl]<IntPtr, byte*, IntPtr>)Export("libvlc_media_new_path");
        _mediaAddOption = (delegate* unmanaged[Cdecl]<IntPtr, byte*, void>)Export("libvlc_media_add_option");
        _mediaSlavesAdd = (delegate* unmanaged[Cdecl]<IntPtr, int, uint, byte*, int>)Export("libvlc_media_slaves_add");
        MediaRelease = (delegate* unmanaged[Cdecl]<IntPtr, void>)Export("libvlc_media_release");
        PlayerNew = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr>)Export("libvlc_media_player_new");
        PlayerRelease = (delegate* unmanaged[Cdecl]<IntPtr, void>)Export("libvlc_media_player_release");
        PlayerSetMedia = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)Export("libvlc_media_player_set_media");
        Play = (delegate* unmanaged[Cdecl]<IntPtr, int>)Export("libvlc_media_player_play");
        SetPause = (delegate* unmanaged[Cdecl]<IntPtr, int, void>)Export("libvlc_media_player_set_pause");
        Stop = (delegate* unmanaged[Cdecl]<IntPtr, void>)Export("libvlc_media_player_stop");
        GetState = (delegate* unmanaged[Cdecl]<IntPtr, State>)Export("libvlc_media_player_get_state");
        GetLength = (delegate* unmanaged[Cdecl]<IntPtr, long>)Export("libvlc_media_player_get_length");
        GetTime = (delegate* unmanaged[Cdecl]<IntPtr, long>)Export("libvlc_media_player_get_time");
        SetTime = (delegate* unmanaged[Cdecl]<IntPtr, long, void>)Export("libvlc_media_player_set_time");
        SetRate = (delegate* unmanaged[Cdecl]<IntPtr, float, int>)Export("libvlc_media_player_set_rate");
        VideoSetCallbacks = (delegate* unmanaged[Cdecl]<IntPtr, delegate* unmanaged[Cdecl]<IntPtr, IntPtr*, IntPtr>, IntPtr,
            delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>, IntPtr, void>)Export("libvlc_video_set_callbacks");
        VideoSetFormatCallbacks = (delegate* unmanaged[Cdecl]<IntPtr, delegate* unmanaged[Cdecl]<IntPtr*, byte*, uint*, uint*, uint*, uint*, uint>,
            IntPtr, void>)Export("libvlc_video_set_format_callbacks");
        _mediaGetTracks = (delegate* unmanaged[Cdecl]<IntPtr, MediaTrack***, uint>)Export("libvlc_media_tracks_get");
        _mediaReleaseTracks = (delegate* unmanaged[Cdecl]<MediaTrack**, uint, void>)Export("libvlc_media_tracks_release");
        VideoSetSubtitles = (delegate* unmanaged[Cdecl]<IntPtr, int, int>)Export("libvlc_video_set_spu");
        AudioSetCallbacks = (delegate* unmanaged[Cdecl]<IntPtr, delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, long, void>,
            delegate* unmanaged[Cdecl]<IntPtr, long, void>, delegate* unmanaged[Cdecl]<IntPtr, long, void>, delegate* unmanaged[Cdecl]<IntPtr, long, void>,
            IntPtr, IntPtr, void>)Export("libvlc_audio_set_callbacks");
        _audioSetFormat = (delegate* unmanaged[Cdecl]<IntPtr, byte*, uint, uint, void>)Export("libvlc_audio_set_format");
        AudioSetTrack = (delegate* unmanaged[Cdecl]<IntPtr, int, int>)Export("libvlc_audio_set_track");
        _audioGetTracks = (delegate* unmanaged[Cdecl]<IntPtr, TrackDescription*>)Export("libvlc_audio_get_track_description");
        _releaseTracks = (delegate* unmanaged[Cdecl]<TrackDescription*, void>)Export("libvlc_track_description_list_release");
    }
    private static IntPtr Export(string name) => NativeLibrary.GetExport(_library, name);

    /// <summary>
    /// The last thing that went wrong in any video, or null
    /// </summary>
    public static string LastMessage { get; private set; }
    /// <summary>
    /// Gets everything VLC has to say, for debugging. Called on its threads
    /// </summary>
    public static Action<string> DebugLog;
    private const int ErrorLevel = 4;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnLog(IntPtr user, int level, IntPtr context, IntPtr format, IntPtr arguments)
    {
        if (level < ErrorLevel && DebugLog is null) return;
        try
        {
            var buffer = stackalloc byte[512];
            _ = FormatMessage(buffer, 511, format, arguments);
            var message = Text((IntPtr)buffer);
            //parameters of addresses can have the user's IP and keys in them, and people share their logs
            if (level >= ErrorLevel) LastMessage = AddressParameters().Replace(message, "?...");
            DebugLog?.Invoke(message);
        }
        catch
        {
            //only a message, and this can't throw into VLC
        }
    }
    [GeneratedRegex(@"\?[^\s']+")]
    private static partial Regex AddressParameters();
    [DllImport("msvcrt", EntryPoint = "_vsnprintf", CallingConvention = CallingConvention.Cdecl)]
    private static extern int FormatMessage(byte* buffer, nuint size, IntPtr format, IntPtr arguments);

    [StructLayout(LayoutKind.Sequential)]
    private struct TrackDescription
    {
        public int Id;
        public IntPtr Name;
        public TrackDescription* Next;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MediaTrack
    {
        public uint Codec;
        public uint OriginalCodec;
        public int Id;
        public int Type; //0 audio, 1 video, 2 text
        public int Profile;
        public int Level;
        public VideoTrack* Video; //only if that's the type
        public uint Bitrate;
        public IntPtr Language;
        public IntPtr Description;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct VideoTrack
    {
        public uint Height;
        public uint Width;
        public uint AspectNumerator;
        public uint AspectDenominator;
        public uint RateNumerator;
        public uint RateDenominator;
        public Orientation Orientation;
    }
    /// <summary>
    /// Which side of the visible picture the first row and column of the stored one are on
    /// </summary>
    public enum Orientation
    {
        TopLeft,
        TopRight,
        BottomLeft,
        BottomRight,
        LeftTop,
        LeftBottom,
        RightTop,
        RightBottom,
    }

    private static delegate* unmanaged[Cdecl]<IntPtr, MediaTrack***, uint> _mediaGetTracks;
    private static delegate* unmanaged[Cdecl]<MediaTrack**, uint, void> _mediaReleaseTracks;
    private static delegate* unmanaged[Cdecl]<int, IntPtr*, IntPtr> _new;
    private static delegate* unmanaged[Cdecl]<IntPtr, delegate* unmanaged[Cdecl]<IntPtr, int, IntPtr, IntPtr, IntPtr, void>, IntPtr, void> _logSet;
    private static delegate* unmanaged[Cdecl]<IntPtr> _getVersion;
    private static delegate* unmanaged[Cdecl]<IntPtr> _errmsg;
    private static delegate* unmanaged[Cdecl]<IntPtr, byte*, IntPtr> _mediaNewLocation;
    private static delegate* unmanaged[Cdecl]<IntPtr, byte*, IntPtr> _mediaNewPath;
    private static delegate* unmanaged[Cdecl]<IntPtr, byte*, void> _mediaAddOption;
    private static delegate* unmanaged[Cdecl]<IntPtr, int, uint, byte*, int> _mediaSlavesAdd;
    private static delegate* unmanaged[Cdecl]<IntPtr, byte*, uint, uint, void> _audioSetFormat;
    private static delegate* unmanaged[Cdecl]<IntPtr, TrackDescription*> _audioGetTracks;
    private static delegate* unmanaged[Cdecl]<TrackDescription*, void> _releaseTracks;

    /// <summary>
    /// VLC's clock in microseconds, the timestamps of audio samples are relative to it
    /// </summary>
    public static delegate* unmanaged[Cdecl]<long> Clock;
    public static delegate* unmanaged[Cdecl]<IntPtr, void> MediaRelease;
    public static delegate* unmanaged[Cdecl]<IntPtr, IntPtr> PlayerNew;
    public static delegate* unmanaged[Cdecl]<IntPtr, void> PlayerRelease;
    public static delegate* unmanaged[Cdecl]<IntPtr, int> Play;
    public static delegate* unmanaged[Cdecl]<IntPtr, int, void> SetPause;
    public static delegate* unmanaged[Cdecl]<IntPtr, void> Stop;
    public static delegate* unmanaged[Cdecl]<IntPtr, State> GetState;
    public static delegate* unmanaged[Cdecl]<IntPtr, long> GetLength;
    public static delegate* unmanaged[Cdecl]<IntPtr, long> GetTime;
    public static delegate* unmanaged[Cdecl]<IntPtr, long, void> SetTime;
    public static delegate* unmanaged[Cdecl]<IntPtr, float, int> SetRate;
    public static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void> PlayerSetMedia;
    public static delegate* unmanaged[Cdecl]<IntPtr, int, int> VideoSetSubtitles;
    public static delegate* unmanaged[Cdecl]<IntPtr, int, int> AudioSetTrack;
    //player, lock (user, planes) -> picture, unlock, display (user, picture), user
    public static delegate* unmanaged[Cdecl]<IntPtr, delegate* unmanaged[Cdecl]<IntPtr, IntPtr*, IntPtr>, IntPtr,
        delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>, IntPtr, void> VideoSetCallbacks;
    //player, setup (user, chroma, width, height, pitches, lines) -> number of pictures, cleanup
    public static delegate* unmanaged[Cdecl]<IntPtr, delegate* unmanaged[Cdecl]<IntPtr*, byte*, uint*, uint*, uint*, uint*, uint>, IntPtr, void> VideoSetFormatCallbacks;
    //player, play (user, samples, count, timestamp), pause, resume, flush (user, timestamp), drain, user
    public static delegate* unmanaged[Cdecl]<IntPtr, delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, long, void>, delegate* unmanaged[Cdecl]<IntPtr, long, void>,
        delegate* unmanaged[Cdecl]<IntPtr, long, void>, delegate* unmanaged[Cdecl]<IntPtr, long, void>, IntPtr, IntPtr, void> AudioSetCallbacks;

    public static string LastError() => Text(_errmsg());
    private static string Text(IntPtr text) => Marshal.PtrToStringUTF8(text);

    public static IntPtr CreateMedia(string source)
    {
        var isLocation = source.Contains("://");
        if (!isLocation) source = Path.GetFullPath(source); //the host uses slashes, but VLC only takes backslashes in paths
        fixed (byte* text = Encoding.UTF8.GetBytes(source + '\0'))
        {
            var media = isLocation ? _mediaNewLocation(_instance, text) : _mediaNewPath(_instance, text);
            return media != IntPtr.Zero ? media : throw new ArgumentException($"VLC can't open {(isLocation ? "this address" : "this path")}: {LastError()}");
        }
    }
    public static void AddOption(IntPtr media, string option)
    {
        fixed (byte* text = Encoding.UTF8.GetBytes(option + '\0')) _mediaAddOption(media, text);
    }
    /// <summary>
    /// Plays the sound of another address together with this one
    /// </summary>
    public static void AddAudioSource(IntPtr media, string source)
    {
        if (!source.Contains("://")) source = new Uri(source).AbsoluteUri;
        fixed (byte* text = Encoding.UTF8.GetBytes(source + '\0')) _mediaSlavesAdd(media, SlaveTypeAudio, 4, text);
    }
    /// <summary>
    /// Makes VLC convert the sound to 16 bit stereo
    /// </summary>
    public static void SetAudioFormat(IntPtr player, int sampleRate)
    {
        fixed (byte* text = "S16N\0"u8) _audioSetFormat(player, text, (uint)sampleRate, 2);
    }
    /// <summary>
    /// Whether there are tracks yet, and what the first one with video says about its orientation
    /// </summary>
    public static bool GetVideoTrack(IntPtr media, out bool hasVideo, out Orientation orientation)
    {
        hasVideo = false;
        orientation = Orientation.TopLeft;
        MediaTrack** tracks;
        var count = _mediaGetTracks(media, &tracks);
        if (count == 0) return false;
        for (var i = 0; i < count && !hasVideo; i++)
        {
            if (tracks[i]->Type != 1) continue;
            hasVideo = true;
            orientation = tracks[i]->Video->Orientation;
        }
        _mediaReleaseTracks(tracks, count);
        return true;
    }
    /// <summary>
    /// The first one is VLC's entry for no sound, with the id -1
    /// </summary>
    public static List<(int id, string name)> GetAudioTracks(IntPtr player)
    {
        var tracks = new List<(int, string)>();
        var first = _audioGetTracks(player);
        for (var track = first; track is not null; track = track->Next) tracks.Add((track->Id, Text(track->Name)));
        if (first is not null) _releaseTracks(first);
        return tracks;
    }
}
