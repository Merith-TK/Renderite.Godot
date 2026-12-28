using System;
using System.Threading;
using Renderite.Shared;

namespace Renderite.Godot.Source.Video;

/// <summary>
/// Hands the sound of a video to the host, which plays it. VLC decodes it up to a second ahead, and the host plays whatever it gets
/// right away, so this holds it back until it's due
/// </summary>
public sealed unsafe class VideoAudioOutput : IDisposable
{
    /// <summary>
    /// How much earlier than due the host gets it, in microseconds. It takes about that long until it's heard
    /// </summary>
    private const long Lead = 30_000;
    /// <summary>
    /// VLC goes on during the pause of a live stream, that sound shouldn't be heard later
    /// </summary>
    private const long MaxDelay = 200_000;
    private const int Channels = 2;

    private struct Block
    {
        public int Start;
        public int Count;
        public long Time;
    }

    private readonly Action<string> _log;
    private readonly VideoTextureAudioWriter _writer;
    private readonly float[] _samples;
    private readonly float[] _output;
    private readonly Block[] _blocks = new Block[1024];
    private int _firstBlock;
    private int _blockCount;
    private int _nextSample;
    private int _sampleCount;
    private volatile bool _paused;
    private volatile bool _disposed;
    private readonly object _lock = new();

    public VideoAudioOutput(string queueName, int queueCapacity, int sampleRate, Action<string> log)
    {
        _log = log;
        _writer = new VideoTextureAudioWriter(queueName, queueCapacity);
        _samples = new float[sampleRate * Channels * 2];
        _output = new float[Math.Min(8192, queueCapacity / sizeof(float) / 4)];
        new Thread(Run) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "Video audio" }.Start();
    }

    /// <param name="samples">Interleaved</param>
    /// <param name="count">Per channel</param>
    /// <param name="time">When they should be heard, on VLC's clock</param>
    public void Write(short* samples, int count, long time)
    {
        count *= Channels;
        lock (_lock)
        {
            //can only be full if nobody takes anything out, because the video is paused or seeks a lot
            if (count == 0 || _blockCount == _blocks.Length || _sampleCount + count > _samples.Length) return;
            _blocks[(_firstBlock + _blockCount++) % _blocks.Length] = new Block { Start = _nextSample, Count = count, Time = time };
            _sampleCount += count;
            for (var i = 0; i < count; i++)
            {
                _samples[_nextSample] = samples[i] * (1f / 32768f);
                if (++_nextSample == _samples.Length) _nextSample = 0;
            }
        }
    }
    public void Flush()
    {
        lock (_lock)
        {
            _blockCount = 0;
            _sampleCount = 0;
        }
    }
    public bool Paused
    {
        set => _paused = value;
    }

    private void Run()
    {
        try
        {
            while (!_disposed)
            {
                var wait = 5;
                var count = 0;
                var dropped = false;
                lock (_lock)
                {
                    if (_blockCount > 0 && !_paused)
                    {
                        ref var block = ref _blocks[_firstBlock];
                        var early = block.Time - Lead - LibVlc.Clock();
                        if (early > 0) wait = (int)Math.Clamp(early / 1000, 1, 5);
                        else
                        {
                            count = Math.Min(block.Count, _output.Length);
                            var untilEnd = Math.Min(count, _samples.Length - block.Start);
                            Array.Copy(_samples, block.Start, _output, 0, untilEnd);
                            Array.Copy(_samples, 0, _output, untilEnd, count - untilEnd);
                            _sampleCount -= count;
                            if (early < -MaxDelay) dropped = true;
                            block.Start = (block.Start + count) % _samples.Length;
                            block.Count -= count;
                            if (block.Count == 0)
                            {
                                _firstBlock = (_firstBlock + 1) % _blocks.Length;
                                _blockCount--;
                            }
                        }
                    }
                }
                if (dropped) continue;
                if (count > 0) _writer.Write(_output.AsSpan(0, count)); //does nothing if the host doesn't keep up
                else Thread.Sleep(wait);
            }
        }
        catch (Exception ex)
        {
            _log($"The sound of a video stopped: {ex.Message}");
        }
        finally
        {
            _writer.Dispose();
        }
    }

    public void Dispose() => _disposed = true;
}
