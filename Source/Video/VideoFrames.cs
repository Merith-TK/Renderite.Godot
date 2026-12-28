using System;
using System.Runtime.InteropServices;

namespace Renderite.Godot.Source.Video;

/// <summary>
/// Three pictures in native memory: one that VLC writes to, the newest finished one, and one that's being uploaded. So neither side
/// waits for the other
/// </summary>
public sealed unsafe class VideoFrames
{
    public readonly int Width;
    public readonly int Height;
    /// <summary>
    /// The colors use the whole range of a byte, instead of 16 to 235
    /// </summary>
    public readonly bool FullRange;
    /// <summary>
    /// Bytes per row, the rows of the color planes have half of that. VLC wants them aligned
    /// </summary>
    public readonly int Pitch;
    public int ChromaPitch => Pitch / 2;
    public int ChromaHeight => (Height + 1) / 2;
    private int PlaneSize => Pitch * Height;
    private int ChromaPlaneSize => ChromaPitch * ChromaHeight;

    private readonly byte*[] _pictures = new byte*[3];
    private int _writing;
    private int _newest = 1;
    private int _reading = 2;
    private bool _isNew;
    private bool _readerActive;
    private bool _closed;
    private readonly object _lock = new();

    public VideoFrames(int width, int height, bool fullRange)
    {
        Width = width;
        Height = height;
        FullRange = fullRange;
        Pitch = (width + 63) & ~63;
        for (var i = 0; i < 3; i++) _pictures[i] = (byte*)NativeMemory.AlignedAlloc((nuint)(PlaneSize + 2 * ChromaPlaneSize), 64);
    }

    /// <summary>
    /// Where VLC puts the brightness and the two color planes of the next picture
    /// </summary>
    public void GetPlanes(IntPtr* planes)
    {
        var picture = _pictures[_writing];
        planes[0] = (IntPtr)picture;
        planes[1] = (IntPtr)(picture + PlaneSize);
        planes[2] = (IntPtr)(picture + PlaneSize + ChromaPlaneSize);
    }
    /// <summary>
    /// The picture from GetPlanes is finished
    /// </summary>
    public void Publish()
    {
        lock (_lock)
        {
            (_writing, _newest) = (_newest, _writing);
            _isNew = true;
        }
    }

    /// <summary>
    /// Returns false if there's no new picture. Otherwise its planes can be read until EndRead
    /// </summary>
    public bool TryBeginRead(out ReadOnlySpan<byte> y, out ReadOnlySpan<byte> u, out ReadOnlySpan<byte> v)
    {
        y = u = v = default;
        lock (_lock)
        {
            if (!_isNew || _closed) return false;
            _isNew = false;
            _readerActive = true;
            (_reading, _newest) = (_newest, _reading);
        }
        var picture = _pictures[_reading];
        y = new ReadOnlySpan<byte>(picture, PlaneSize);
        u = new ReadOnlySpan<byte>(picture + PlaneSize, ChromaPlaneSize);
        v = new ReadOnlySpan<byte>(picture + PlaneSize + ChromaPlaneSize, ChromaPlaneSize);
        return true;
    }
    public void EndRead()
    {
        lock (_lock)
        {
            _readerActive = false;
            if (_closed) FreeMemory();
        }
    }

    /// <summary>
    /// Call this when VLC doesn't use it anymore
    /// </summary>
    public void Close()
    {
        lock (_lock)
        {
            if (_closed) return;
            _closed = true;
            if (!_readerActive) FreeMemory();
        }
    }
    private void FreeMemory()
    {
        for (var i = 0; i < 3; i++)
        {
            NativeMemory.AlignedFree(_pictures[i]);
            _pictures[i] = null;
        }
    }
}
