using System;
using System.Runtime.InteropServices;
using Godot;
using Renderite.Godot.Source.Helpers;

namespace Renderite.Godot.Source.Splats;

/// <summary>
/// Helpers for the shaders in Resources/Compute
/// </summary>
public static class SplatShaders
{
    /// <summary>
    /// Null if godot runs with a renderer that can't do this
    /// </summary>
    public static readonly RenderingDevice Device = RenderingServer.GetRenderingDevice();

    public static Rid Load(string name)
    {
        var code = GD.Load<RDShaderFile>($"res://Resources/Compute/{name}.glsl").GetSpirV();
        var error = code.CompileErrorCompute + code.CompileErrorVertex + code.CompileErrorFragment;
        if (error.Length > 0) throw new InvalidOperationException($"Shader {name} doesn't compile: {error}");
        return SafeCalls.Call(code, i => Device.ShaderCreateFromSpirV(i, name));
    }
    public static (Rid shader, Rid pipeline) LoadCompute(string name)
    {
        var shader = Load(name);
        return (shader, Device.CreateComputePipeline(shader));
    }

    public static Rid CreateBuffer(long bytes, RenderingDevice.StorageBufferUsage usage = 0) 
    {
        var buffer = bytes <= uint.MaxValue ? Device.StorageBufferCreate((uint)bytes, [], usage) : new Rid();
        return buffer.IsValid ? buffer : throw new OutOfMemoryException($"No buffer of {bytes} bytes");
    }

    public static RDUniform Uniform(int binding, Rid buffer, RenderingDevice.UniformType type = RenderingDevice.UniformType.StorageBuffer)
    {
        var uniform = new RDUniform { Binding = binding, UniformType = type };
        uniform.AddId(buffer);
        return uniform;
    }
    public static RDUniform Uniform(int binding, Rid sampler, Rid texture)
    {
        var uniform = new RDUniform { Binding = binding, UniformType = RenderingDevice.UniformType.SamplerWithTexture };
        uniform.AddId(sampler);
        uniform.AddId(texture);
        return uniform;
    }

    public static void PushConstants(long list, ReadOnlySpan<uint> values) =>
        Device.ComputeListSetPushConstant(list, MemoryMarshal.AsBytes(values), (uint)values.Length * sizeof(uint));

    public static uint Groups(long count, int size) => (uint)((count + size - 1) / size);
}
