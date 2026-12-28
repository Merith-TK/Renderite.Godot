using System;
using System.Diagnostics;
using System.Threading;

namespace Renderite.Godot.Source.Desktop;

/// <summary>
/// Watches one display with the Desktop Duplication API, on a thread of its own. Doesn't use godot. The picture is only copied when
/// something changed, and nothing new is copied until the last one was read
/// </summary>
public sealed unsafe class DesktopCapture : IDisposable
{
    /// <summary>
    /// The display can be locked, change its resolution, or belong to a fullscreen game. Unity's plugin tries again after a second too
    /// </summary>
    private const int RetryMilliseconds = 1000;
    private const double MinimumInterval = 1 / 60.0;

    private readonly string _name;
    private readonly Action<string> _log;
    private readonly AutoResetEvent _wake = new(false);
    private readonly ManualResetEventSlim _finished = new(false);
    private volatile bool _disposed;

    private IntPtr _device;
    private IntPtr _context;
    private IntPtr _duplication;
    private IntPtr _staging;
    private int _width;
    private int _height;

    /// <summary>
    /// Some rows of the display, which stay the same until EndRead
    /// </summary>
    public struct Picture
    {
        public int Width;
        public int Height;
        /// <summary>
        /// Bytes per row. The pixels are BGRA with undefined alpha
        /// </summary>
        public int Pitch;
        /// <summary>
        /// Start of the first row, also if that didn't change
        /// </summary>
        public IntPtr Data;
        public int ChangedStart;
        public int ChangedEnd;
    }
    private Picture _picture;
    private volatile bool _ready;

    /// <param name="name">Of the display, the index can change</param>
    public DesktopCapture(string name, Action<string> log)
    {
        _name = name;
        _log = log;
        new Thread(Run) { IsBackground = true, Name = "Desktop capture" }.Start();
    }

    public bool TryBeginRead(out Picture picture)
    {
        picture = default;
        if (!_ready || _disposed) return false;
        picture = _picture;
        return true;
    }
    public void EndRead()
    {
        _ready = false;
        _wake.Set();
    }
    /// <summary>
    /// Don't read anything after this
    /// </summary>
    public void Dispose()
    {
        _disposed = true;
        _wake.Set();
    }
    public bool WaitUntilFinished(TimeSpan timeout) => _finished.Wait(timeout);

    private void Run()
    {
        string lastError = null;
        try
        {
            while (!_disposed)
            {
                var error = Start();
                if (error is null)
                {
                    _log(lastError is null ? $"Showing {_name}" : $"Showing {_name} again");
                    error = Watch();
                }
                Stop();
                if (error is null) continue;
                //can go on for hours
                if (error != lastError) _log($"Can't show {_name} at the moment: {error}");
                lastError = error;
                if (!_disposed) _wake.WaitOne(RetryMilliseconds);
            }
        }
        catch (Exception ex)
        {
            _log($"Showing {_name} failed: {ex}");
        }
        finally
        {
            Stop();
            _finished.Set();
        }
    }

    private static string Error(string action, int result) => $"{action} (0x{result:X8})";

    /// <summary>
    /// Returns what went wrong, or null
    /// </summary>
    private string Start()
    {
        //a new one every time, because it only knows the displays that existed when it was created
        var result = Dxgi.CreateDXGIFactory1(Dxgi.Factory1, out var factory);
        if (result < 0) return Error("no DXGI", result);
        try
        {
            for (uint adapterIndex = 0; Dxgi.EnumAdapters(factory, adapterIndex, out var adapter) >= 0; adapterIndex++)
            {
                try
                {
                    for (uint outputIndex = 0; Dxgi.EnumOutputs(adapter, outputIndex, out var output) >= 0; outputIndex++)
                    {
                        try
                        {
                            if (Dxgi.GetDescription(output, out var description) >= 0 && new string(description.DeviceName) == _name) return Start(adapter, output);
                        }
                        finally
                        {
                            Dxgi.Release(ref output);
                        }
                    }
                }
                finally
                {
                    Dxgi.Release(ref adapter);
                }
            }
        }
        finally
        {
            Dxgi.Release(ref factory);
        }
        return "it isn't connected";
    }
    private string Start(IntPtr adapter, IntPtr output)
    {
        //has to be the graphics card that the display is connected to
        var result = Dxgi.D3D11CreateDevice(adapter, 0, IntPtr.Zero, 0, IntPtr.Zero, 0, 7, out _device, IntPtr.Zero, out _context);
        if (result < 0) return Error("no Direct3D device", result);
        result = Dxgi.QueryInterface(output, Dxgi.Output1, out var output1);
        if (result < 0) return Error("not supported by this version of Windows", result);
        result = Dxgi.DuplicateOutput(output1, _device, out _duplication);
        Dxgi.Release(ref output1);
        return result < 0 ? Error("Windows doesn't allow it", result) : null;
    }

    private void Stop()
    {
        //the picture is in the staging texture
        while (_ready && !_disposed) _wake.WaitOne(10);
        Unmap();
        Dxgi.Release(ref _staging);
        Dxgi.Release(ref _duplication);
        Dxgi.Release(ref _context);
        Dxgi.Release(ref _device);
        _width = _height = 0;
    }
    private bool _mapped;
    private void Unmap()
    {
        if (_mapped) Dxgi.Unmap(_context, _staging);
        _mapped = false;
    }

    private string Watch()
    {
        long lastFrame = 0;
        var complete = false;
        while (!_disposed)
        {
            if (_ready)
            {
                _wake.WaitOne(100);
                continue;
            }
            var wait = MinimumInterval - Stopwatch.GetElapsedTime(lastFrame).TotalSeconds;
            if (wait > 0.001) Thread.Sleep((int)(wait * 1000));

            //short, so it can stop quickly
            var result = Dxgi.AcquireNextFrame(_duplication, 100, out var info, out var resource);
            if (result == Dxgi.WaitTimeout) continue;
            if (result < 0) return Error("lost it", result);
            lastFrame = Stopwatch.GetTimestamp();

            string error = null;
            int start = 0, end = 0;
            if (info.LastPresentTime != 0 || !complete)
            {
                error = Copy(resource, complete, out start, out end);
                complete |= info.LastPresentTime != 0;
            }
            Dxgi.Release(ref resource);
            Dxgi.ReleaseFrame(_duplication);
            if (error is not null) return error;
            if (end <= start) continue;

            result = Dxgi.MapForReading(_context, _staging, out var mapped);
            if (result < 0) return Error("can't read the picture", result);
            _mapped = true;
            _picture = new Picture { Width = _width, Height = _height, Pitch = (int)mapped.RowPitch, Data = mapped.Data, ChangedStart = start, ChangedEnd = end };
            _ready = true;
        }
        return null;
    }

    private string Copy(IntPtr resource, bool changesOnly, out int start, out int end)
    {
        start = end = 0;
        var result = Dxgi.QueryInterface(resource, Dxgi.Texture2D, out var texture);
        if (result < 0) return Error("no texture", result);
        try
        {
            Unmap();
            Dxgi.GetTextureDescription(texture, out var description);
            if (description.Format != Dxgi.Bgra8) return $"unknown format {description.Format}";
            if (description.Width != _width || description.Height != _height)
            {
                Dxgi.Release(ref _staging);
                _width = (int)description.Width;
                _height = (int)description.Height;
                description.MipLevels = description.ArraySize = 1;
                description.Usage = 3; //staging
                description.BindFlags = description.MiscFlags = 0;
                description.CpuAccessFlags = 0x20000; //read
                result = Dxgi.CreateTexture2D(_device, description, out _staging);
                if (result < 0) return Error("no memory for the picture", result);
                changesOnly = false;
            }
            if (!changesOnly || !GetChangedRows(out start, out end)) (start, end) = (0, _height);
            if (end > start) Dxgi.CopyRows(_context, _staging, texture, _width, start, end);
            return null;
        }
        finally
        {
            Dxgi.Release(ref texture);
        }
    }

    private readonly Dxgi.Rect[] _dirtyRects = new Dxgi.Rect[1024];
    private readonly Dxgi.MoveRect[] _moveRects = new Dxgi.MoveRect[256];
    /// <summary>
    /// Returns false if everything could have changed
    /// </summary>
    private bool GetChangedRows(out int start, out int end)
    {
        start = _height;
        end = 0;
        fixed (Dxgi.MoveRect* rects = _moveRects)
        {
            var size = (uint)(_moveRects.Length * sizeof(Dxgi.MoveRect));
            if (Dxgi.GetFrameMoveRects(_duplication, ref size, rects) < 0) return false;
            for (var i = 0; i < size / sizeof(Dxgi.MoveRect); i++) (start, end) = (Math.Min(start, rects[i].Destination.Top), Math.Max(end, rects[i].Destination.Bottom));
        }
        fixed (Dxgi.Rect* rects = _dirtyRects)
        {
            var size = (uint)(_dirtyRects.Length * sizeof(Dxgi.Rect));
            if (Dxgi.GetFrameDirtyRects(_duplication, ref size, rects) < 0) return false;
            for (var i = 0; i < size / sizeof(Dxgi.Rect); i++) (start, end) = (Math.Min(start, rects[i].Top), Math.Max(end, rects[i].Bottom));
        }
        start = Math.Clamp(start, 0, _height);
        end = Math.Clamp(end, 0, _height);
        return true;
    }
}
