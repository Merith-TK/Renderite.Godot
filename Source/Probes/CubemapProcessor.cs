using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Godot;
using Renderite.Shared;
using Renderite.Godot.Source.Helpers;

namespace Renderite.Godot.Source;

/// <summary>
/// A cubemap in unity's space that the graphics card writes, with mips
/// </summary>
public class ProbeCubemap
{
    public readonly int Size;
    public readonly int Mips;
    /// <summary>
    /// For the rendering device
    /// </summary>
    public readonly Rid Data;
    /// <summary>
    /// For materials
    /// </summary>
    public readonly Rid Texture;
    /// <summary>
    /// One for each mip
    /// </summary>
    public readonly Rid[] Levels;

    public ProbeCubemap(int size)
    {
        Size = size;
        Mips = System.Numerics.BitOperations.Log2((uint)size) + 1;
        var device = RenderingServer.GetRenderingDevice();
        Data = device.CreateTexture(new RDTextureFormat
        {
            Width = (uint)size,
            Height = (uint)size,
            ArrayLayers = 6,
            Mipmaps = (uint)Mips,
            TextureType = RenderingDevice.TextureType.Cube,
            Format = RenderingDevice.DataFormat.R16G16B16A16Sfloat,
            UsageBits = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.StorageBit | RenderingDevice.TextureUsageBits.CanCopyFromBit,
        });
        Levels = Enumerable.Range(0, Mips).Select(i => SafeCalls.Call(new RDTextureView(), view => device.TextureCreateSharedFromSlice(view, Data, 0, (uint)i, 1, RenderingDevice.TextureSliceType.Cubemap))).ToArray();
        Texture = RenderingServer.TextureRdCreate(Data, RenderingServer.TextureLayeredType.Cubemap);
    }

    public void Free()
    {
        RenderingServer.FreeRid(Texture);
        RenderingServer.GetRenderingDevice().FreeRid(Data); //also frees the levels
    }
}

/// <summary>
/// Compute shaders for the cubemaps of reflection probes: blurs them for rough surfaces, and calculates the ambient light they give
/// </summary>
public static class CubemapProcessor
{
    /// <summary>
    /// Makes a cubemap out of six pictures, in the order +X, -X, +Y, -Y, +Z, -Z
    /// </summary>
    /// <param name="faces">Textures of the rendering device, as large as the cubemap</param>
    /// <param name="scratch">Another cubemap with the same size</param>
    /// <param name="hdr">Whether it can be brighter than white</param>
    public static void Combine(Rid[] faces, ProbeCubemap scratch, ProbeCubemap target, bool hdr)
    {
        var device = RenderingServer.GetRenderingDevice();
        foreach (var cubemap in new[] { scratch, target })
            for (var i = 0; i < 6; i++) Dispatch(device, Copy, faces[i], cubemap.Levels[0], cubemap.Size, i, hdr ? 65504f : 1f, 0f, 1);
        for (var i = 1; i < scratch.Mips; i++) Dispatch(device, Shrink, scratch.Levels[i - 1], scratch.Levels[i], scratch.Size >> i, 0, 0f, 0f, 6);
        for (var i = 1; i < target.Mips; i++)
            Dispatch(device, Blur, scratch.Data, target.Levels[i], target.Size >> i, 0, Exponents[Mathf.Min(i, Exponents.Length - 1)], target.Size, 6);
    }

    //the width of unity's blur for each mip, as the exponent of a cosine. fitted to cubemaps from its realtime probes, the same for all sizes
    private static readonly float[] Exponents = [0f, 1200f, 85f, 17.6f, 7f, 4.5f, 1f];

    private static void Dispatch(RenderingDevice device, Lazy<(Rid shader, Rid pipeline)> program, Rid source, Rid target, int size, int layer, float a, float b, int layers)
    {
        var (shader, pipeline) = program.Value;
        var input = new RDUniform { Binding = 0, UniformType = RenderingDevice.UniformType.SamplerWithTexture };
        input.AddId(Sampler.Value);
        input.AddId(source);
        var output = new RDUniform { Binding = 1, UniformType = RenderingDevice.UniformType.Image };
        output.AddId(target);
        var constants = MemoryMarshal.AsBytes<float>([size, layer, a, b]);
        var list = device.ComputeListBegin();
        device.ComputeListBindComputePipeline(list, pipeline);
        device.ComputeListBindUniformSet(list, UniformSetCacheRD.GetCache(shader, 0, [input, output]), 0);
        device.ComputeListSetPushConstant(list, constants, (uint)constants.Length);
        device.ComputeListDispatch(list, (uint)(size + 7) / 8, (uint)(size + 7) / 8, (uint)layers);
        device.ComputeListEnd();
    }

    /// <summary>
    /// The ambient light from a cubemap in unity's space, as spherical harmonics. Calls back a few frames later, with null if it failed
    /// </summary>
    /// <param name="texture">Of the rendering device</param>
    public static void ComputeAmbient(Rid texture, int size, bool srgb, Action<RenderSH2?> finished)
    {
        var device = RenderingServer.GetRenderingDevice();
        const int groups = AmbientSize / 8;
        const int length = groups * groups * 6 * 9 * 4 * sizeof(float);
        var buffer = device.StorageBufferCreate(length);
        var (shader, pipeline) = Ambient.Value;
        var input = new RDUniform { Binding = 0, UniformType = RenderingDevice.UniformType.SamplerWithTexture };
        input.AddId(Sampler.Value);
        input.AddId(texture);
        var output = new RDUniform { Binding = 1, UniformType = RenderingDevice.UniformType.StorageBuffer };
        output.AddId(buffer);
        var set = device.CreateUniformSet([input, output], shader, 0);
        if (!set.IsValid)
        {
            device.FreeRid(buffer);
            finished(null);
            return;
        }
        var constants = MemoryMarshal.AsBytes<float>([AmbientSize, Mathf.Max(0f, Mathf.Log(size / (float)AmbientSize) / Mathf.Log(2f)), srgb ? 1f : 0f, 0f]);
        var list = device.ComputeListBegin();
        device.ComputeListBindComputePipeline(list, pipeline);
        device.ComputeListBindUniformSet(list, set, 0);
        device.ComputeListSetPushConstant(list, constants, (uint)constants.Length);
        device.ComputeListDispatch(list, groups, groups, 6);
        device.ComputeListEnd();

        void Read(byte[] data)
        {
            if (device.UniformSetIsValid(set)) device.FreeRid(set); //it goes away with the texture, which can be replaced in the meantime
            device.FreeRid(buffer);
            if (data.Length < length)
            {
                finished(null);
                return;
            }
            var values = MemoryMarshal.Cast<byte, Vector4>(data);
            var sums = new Vector3[9];
            for (var i = 0; i < values.Length; i++) sums[i % 9] += new Vector3(values[i].X, values[i].Y, values[i].Z);
            RenderVector3 Get(int i) => new(sums[i].X, sums[i].Y, sums[i].Z);
            finished(new RenderSH2(Get(0), Get(1), Get(2), Get(3), Get(4), Get(5), Get(6), Get(7), Get(8)));
        }
        if (device.BufferGetDataAsync(buffer, Callable.From<byte[]>(Read)) != Error.Ok) Read([]);
    }
    private const int AmbientSize = 64;

    private static readonly Lazy<Rid> Sampler = new(() => RenderingServer.GetRenderingDevice().SamplerCreate(new RDSamplerState
    {
        MinFilter = RenderingDevice.SamplerFilter.Linear,
        MagFilter = RenderingDevice.SamplerFilter.Linear,
        MipFilter = RenderingDevice.SamplerFilter.Linear,
        MaxLod = 16f,
    }));

    private static Lazy<(Rid shader, Rid pipeline)> Program(string code) => new(() =>
    {
        var device = RenderingServer.GetRenderingDevice();
        var compiled = SafeCalls.Call(new RDShaderSource { SourceCompute = Common + code }, i => device.ShaderCompileSpirVFromSource(i));
        if (compiled.CompileErrorCompute.Length > 0) GD.PrintErr($"Cubemap shader error: {compiled.CompileErrorCompute}");
        var shader = SafeCalls.Call(compiled, i => device.ShaderCreateFromSpirV(i));
        return (shader, device.CreateComputePipeline(shader));
    });

    private const string Common = """
        #version 450
        layout(local_size_x = 8, local_size_y = 8) in;
        layout(push_constant, std430) uniform Constants { float size; float layer; float a; float b; };

        // unity's directions, x and y are 0 to 1 from the top left
        vec3 direction(vec2 uv, uint face)
        {
            vec2 p = uv * 2.0 - 1.0;
            switch (face)
            {
                case 0u: return vec3(1.0, -p.y, -p.x);
                case 1u: return vec3(-1.0, -p.y, p.x);
                case 2u: return vec3(p.x, 1.0, p.y);
                case 3u: return vec3(p.x, -1.0, -p.y);
                case 4u: return vec3(p.x, -p.y, 1.0);
                default: return vec3(-p.x, -p.y, -1.0);
            }
        }
        """;

    private static readonly Lazy<(Rid shader, Rid pipeline)> Copy = Program("""

        layout(set = 0, binding = 0) uniform sampler2D source;
        layout(set = 0, binding = 1, rgba16f) uniform restrict writeonly imageCube target;
        void main()
        {
            if (any(greaterThanEqual(gl_GlobalInvocationID.xy, uvec2(size)))) return;
            vec3 color = texelFetch(source, ivec2(gl_GlobalInvocationID.xy), 0).rgb;
            // one broken pixel would spread over all rough reflections
            color = mix(clamp(color, vec3(0.0), vec3(a)), vec3(0.0), isnan(color));
            imageStore(target, ivec3(gl_GlobalInvocationID.xy, int(layer)), vec4(color, 1.0));
        }
        """);

    private static readonly Lazy<(Rid shader, Rid pipeline)> Shrink = Program("""

        layout(set = 0, binding = 0) uniform samplerCube source;
        layout(set = 0, binding = 1, rgba16f) uniform restrict writeonly imageCube target;
        void main()
        {
            if (any(greaterThanEqual(gl_GlobalInvocationID.xy, uvec2(size)))) return;
            // between four pixels, so this is their average
            vec3 d = direction((vec2(gl_GlobalInvocationID.xy) + 0.5) / size, gl_GlobalInvocationID.z);
            imageStore(target, ivec3(gl_GlobalInvocationID), vec4(textureLod(source, d, 0.0).rgb, 1.0));
        }
        """);

    //a: exponent, b: size of the largest mip
    private static readonly Lazy<(Rid shader, Rid pipeline)> Blur = Program("""

        layout(set = 0, binding = 0) uniform samplerCube source;
        layout(set = 0, binding = 1, rgba16f) uniform restrict writeonly imageCube target;
        const uint COUNT = 128u;
        const float PI = 3.14159265;
        void main()
        {
            if (any(greaterThanEqual(gl_GlobalInvocationID.xy, uvec2(size)))) return;
            vec3 n = normalize(direction((vec2(gl_GlobalInvocationID.xy) + 0.5) / size, gl_GlobalInvocationID.z));
            vec3 x = normalize(cross(abs(n.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0), n));
            vec3 y = cross(n, x);
            float pixel = 4.0 * PI / (6.0 * b * b);
            vec3 sum = vec3(0.0);
            for (uint i = 0u; i < COUNT; i++)
            {
                // picks more directions where the weight is larger, so all count the same
                float cosine = pow((float(i) + 0.5) / float(COUNT), 1.0 / (a + 1.0));
                float sine = sqrt(1.0 - cosine * cosine);
                float angle = float(i) * 2.39996323;
                // where there are fewer, each stands for a larger area
                float area = 2.0 * PI / ((a + 1.0) * pow(cosine, a) * float(COUNT));
                sum += textureLod(source, (x * cos(angle) + y * sin(angle)) * sine + n * cosine, max(0.5 * log2(area / pixel) + 0.5, 0.0)).rgb;
            }
            imageStore(target, ivec3(gl_GlobalInvocationID), vec4(sum / float(COUNT), 1.0));
        }
        """);

    //layer: mip to read, a: whether it's sRGB encoded
    private static readonly Lazy<(Rid shader, Rid pipeline)> Ambient = Program("""

        layout(set = 0, binding = 0) uniform samplerCube source;
        layout(set = 0, binding = 1, std430) restrict writeonly buffer Sums { vec4 sums[]; };
        shared vec3 colors[64];
        shared vec4 directions[64];
        void main()
        {
            vec3 d = direction((vec2(gl_GlobalInvocationID.xy) + 0.5) / size, gl_GlobalInvocationID.z);
            float squared = dot(d, d);
            vec3 color = textureLod(source, d, layer).rgb;
            if (a > 0.5) color = mix(pow((color + 0.055) / 1.055, vec3(2.4)), color / 12.92, lessThan(color, vec3(0.04045)));
            colors[gl_LocalInvocationIndex] = color;
            // w is the solid angle of the pixel
            directions[gl_LocalInvocationIndex] = vec4(d / sqrt(squared), 4.0 / (size * size * squared * sqrt(squared)));
            barrier();
            uint row = uint(size) / 8u;
            uint start = ((gl_WorkGroupID.z * row + gl_WorkGroupID.y) * row + gl_WorkGroupID.x) * 9u;
            if (gl_LocalInvocationIndex >= 9u) return;
            vec3 sum = vec3(0.0);
            for (int i = 0; i < 64; i++)
            {
                vec4 v = directions[i];
                float basis[9] = float[9](0.2820948, 0.48860252 * v.y, 0.48860252 * v.z, 0.48860252 * v.x, 1.0925485 * v.x * v.y, 1.0925485 * v.y * v.z,
                    0.31539157 * (3.0 * v.z * v.z - 1.0), 1.0925485 * v.x * v.z, 0.54627424 * (v.x * v.x - v.y * v.y));
                sum += colors[i] * v.w * basis[gl_LocalInvocationIndex];
            }
            sums[start + gl_LocalInvocationIndex] = vec4(sum, 0.0);
        }
        """);
}
