using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Renderite.Shared;

namespace Renderite.Godot.Source.SharedMemory;

// From https://github.com/Yellow-Dog-Man/Renderite (Renderite.Unity/IPC), Copyright (c) 2026 Yellow Dog Man Studios s.r.o., MIT License
public class SharedMemoryAccessor
{
    public static SharedMemoryAccessor Instance;

    private Dictionary<int, SharedMemoryView> _views = new();

    public string Prefix { get; private set; }

    public SharedMemoryAccessor(string prefix)
    {
        Prefix = prefix;
        Instance = this;
    }

    public Span<T> AccessData<T>(SharedMemoryBufferDescriptor<T> descriptor) where T : unmanaged =>
        MemoryMarshal.Cast<byte, T>(GetMemoryView(descriptor).RawData.Slice(descriptor.offset, descriptor.length));

    public UnmanagedSpan<T> AccessDataUnmanaged<T>(SharedMemoryBufferDescriptor<T> descriptor) where T : unmanaged =>
        GetMemoryView(descriptor).UnmanagedRawData.Slice(descriptor.offset, descriptor.length).As<T>();

    public SharedMemoryViewSlice<T> AccessSlice<T>(SharedMemoryBufferDescriptor<T> descriptor) where T : unmanaged => 
        new(GetMemoryView(descriptor), descriptor.offset, descriptor.length);

    private SharedMemoryView GetMemoryView<T>(SharedMemoryBufferDescriptor<T> descriptor) where T : unmanaged
    {
        //both messaging threads get here
        lock (_views)
        {
            if (!_views.TryGetValue(descriptor.bufferId, out var value))
            {
                value = new SharedMemoryView(this, descriptor.bufferId, descriptor.bufferCapacity);
                _views.Add(descriptor.bufferId, value);
            }
            return value;
        }
    }

    public void ReleaseView(int bufferId)
    {
        lock (_views)
        {
            if (!_views.TryGetValue(bufferId, out var value)) return;
            value.Dispose();
            _views.Remove(bufferId);
        }
    }
}
