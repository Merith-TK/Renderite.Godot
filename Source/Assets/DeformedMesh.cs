using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;
using Renderite.Godot.Source.Helpers;

namespace Renderite.Godot.Source;

/// <summary>
/// A renderer's own copy of a mesh, deformed by its blendshape weights (see MeshBlendshapes). Bones come afterwards, godot applies
/// them to this mesh like to any other
/// </summary>
public class DeformedMesh
{
    private struct Surface
    {
        public Rid MovedVertices;
        public Rid UniformSet;
        public int MovedCount;
        public byte[] Constants;
    }

    private readonly MeshBlendshapes _blendshapes;
    private readonly Surface[] _surfaces;
    private readonly Rid _weightsBuffer;
    private bool _freed;

    public MeshBlendshapes Blendshapes => _blendshapes;
    /// <summary>
    /// If it's split, each surface is in a mesh of its own, for renderers that have to draw them in order (see MeshInstance)
    /// </summary>
    public (MeshVariant variant, bool split) Kind { get; }
    private readonly Rid[] _meshes;
    public Rid GetMesh(int surface) => Kind.split ? _meshes[surface] : _meshes[0];

    /// <summary>
    /// Can be called on any thread
    /// </summary>
    public DeformedMesh(MeshBlendshapes blendshapes, MeshAsset.ISurfaceSource source, (MeshVariant variant, bool split) kind)
    {
        _blendshapes = blendshapes;
        Kind = kind;
        _ = Pipeline.Value; //so the main thread doesn't have to wait for it later
        _weightsBuffer = CreateBuffer<float>(new float[Math.Max(blendshapes.FrameCount, 1)]);
        _surfaces = new Surface[source.GetSurfaceCount(kind.split)];
        _meshes = new Rid[kind.split ? _surfaces.Length : 1];
        for (var i = 0; i < _meshes.Length; i++) _meshes[i] = RenderingServer.MeshCreate();
        for (var i = 0; i < _surfaces.Length; i++)
        {
            var (arrays, format, primitive, sources) = source.GetSurface(i, kind.variant);
            SafeCalls.AddSurface(GetMesh(i), primitive, arrays, format | RenderingServer.ArrayFormat.FlagUseStorageBuffer);
            var moved = blendshapes.OffsetCount == 0 ? [] : blendshapes.GetMovedVertices(arrays, sources);
            if (moved.Length == 0) continue;
            var hasNormals = format.HasFlag(RenderingServer.ArrayFormat.FormatNormal);
            var hasTangents = format.HasFlag(RenderingServer.ArrayFormat.FormatTangent);
            var changesDirections = blendshapes.HasNormals || blendshapes.HasTangents;
            _surfaces[i] = new Surface
            {
                MovedVertices = CreateBuffer<uint>(moved),
                MovedCount = moved.Length / MeshBlendshapes.MovedVertexSize,
                Constants = MemoryMarshal.AsBytes<uint>(new[]
                {
                    (uint)(moved.Length / MeshBlendshapes.MovedVertexSize),
                    (uint)arrays[(int)global::Godot.Mesh.ArrayType.Vertex].AsVector3Array().Length,
                    //godot adds tangents to meshes that only have normals
                    hasNormals ? 2u : hasTangents ? 1u : 0u,
                    changesDirections && hasNormals ? 1u : 0u,
                    changesDirections && hasTangents ? 1u : 0u,
                    changesDirections ? 7u : 4u,
                    0u, 0u,
                }).ToArray(),
            };
        }
    }

    private float[] _weights;
    private Action _applied;
    /// <summary>
    /// The mesh changes at the end of the frame, in UpdateAll
    /// </summary>
    /// <param name="frameWeights">See MeshBlendshapes.GetFrameWeights. Isn't copied</param>
    /// <param name="applied">Called when it did</param>
    public void SetWeights(float[] frameWeights, Action applied)
    {
        if (_freed) return;
        _weights = frameWeights;
        _applied = applied;
        Pending.Add(this);
    }

    private static readonly HashSet<DeformedMesh> Pending = [];

    /// <summary>
    /// Deforms all meshes with new weights. Main thread only, once per frame
    /// </summary>
    public static void UpdateAll()
    {
        var device = RenderingServer.GetRenderingDevice();
        while (FreedBuffers.TryDequeue(out var buffer)) device.FreeRid(buffer);
        while (FreedMeshes.TryDequeue(out var mesh)) mesh.Free();
        if (Pending.Count == 0) return;
        foreach (var mesh in Pending) mesh.PrepareUpdate(device);
        var list = device.ComputeListBegin();
        device.ComputeListBindComputePipeline(list, Pipeline.Value.pipeline);
        foreach (var mesh in Pending)
            foreach (var surface in mesh._surfaces)
            {
                if (surface.MovedCount == 0) continue;
                device.ComputeListBindUniformSet(list, surface.UniformSet, 0);
                device.ComputeListSetPushConstant(list, surface.Constants, (uint)surface.Constants.Length);
                device.ComputeListDispatch(list, (uint)(surface.MovedCount + 63) / 64, 1, 1);
            }
        device.ComputeListEnd();
        foreach (var mesh in Pending) mesh._applied?.Invoke();
        Pending.Clear();
    }
    private void PrepareUpdate(RenderingDevice device)
    {
        device.BufferUpdate(_weightsBuffer, 0, (uint)_weights.Length * sizeof(float), MemoryMarshal.AsBytes<float>(_weights));
        for (var i = 0; i < _surfaces.Length; i++)
        {
            if (_surfaces[i].MovedCount == 0 || _surfaces[i].UniformSet.IsValid) continue;
            _surfaces[i].UniformSet = device.CreateUniformSet(
            [
                Uniform(0, _blendshapes.OffsetsBuffer),
                Uniform(1, _weightsBuffer),
                Uniform(2, _surfaces[i].MovedVertices),
                Uniform(3, RenderingServer.MeshSurfaceGetVertexBufferRdRid(GetMesh(i), Kind.split ? 0 : i)),
            ], Pipeline.Value.shader, 0);
        }
    }
    private static RDUniform Uniform(int binding, Rid buffer)
    {
        var uniform = new RDUniform { Binding = binding, UniformType = RenderingDevice.UniformType.StorageBuffer };
        uniform.AddId(buffer);
        return uniform;
    }

    private static readonly ConcurrentQueue<DeformedMesh> FreedMeshes = new();
    private static readonly ConcurrentQueue<Rid> FreedBuffers = new();
    /// <summary>
    /// Can be called on any thread, but only the main thread can really free it
    /// </summary>
    public void Free()
    {
        if (OS.GetThreadCallerId() != OS.GetMainThreadId())
        {
            FreedMeshes.Enqueue(this);
            return;
        }
        if (_freed) return;
        _freed = true;
        Pending.Remove(this);
        var device = RenderingServer.GetRenderingDevice();
        foreach (var surface in _surfaces)
        {
            if (surface.UniformSet.IsValid) device.FreeRid(surface.UniformSet);
            if (surface.MovedVertices.IsValid) device.FreeRid(surface.MovedVertices);
        }
        device.FreeRid(_weightsBuffer);
        foreach (var mesh in _meshes) RenderingServer.FreeRid(mesh);
    }
    public static void FreeBuffer(Rid buffer)
    {
        if (buffer.IsValid) FreedBuffers.Enqueue(buffer);
    }
    public static Rid CreateBuffer<T>(ReadOnlySpan<T> data) where T : unmanaged
    {
        var bytes = MemoryMarshal.AsBytes(data);
        return RenderingServer.GetRenderingDevice().StorageBufferCreate((uint)bytes.Length, bytes, 0, 0);
    }

    private static readonly Lazy<(Rid shader, Rid pipeline)> Pipeline = new(() =>
    {
        var device = RenderingServer.GetRenderingDevice();
        var code = SafeCalls.Call(new RDShaderSource { SourceCompute = ShaderCode }, i => device.ShaderCompileSpirVFromSource(i));
        if (code.CompileErrorCompute.Length > 0) GD.PrintErr($"Blendshape shader error: {code.CompileErrorCompute}");
        var shader = SafeCalls.Call(code, i => device.ShaderCreateFromSpirV(i));
        return (shader, device.CreateComputePipeline(shader));
    });

    //encoding of normals and tangents: see godot's skeleton.glsl and Vector3::octahedron_tangent_encode
    private const string ShaderCode = """
        #version 450
        layout(local_size_x = 64) in;

        // see MeshBlendshapes
        layout(set = 0, binding = 0, std430) restrict readonly buffer Offsets { uint data[]; } offsets;
        layout(set = 0, binding = 1, std430) restrict readonly buffer Weights { float data[]; } weights;
        // vertex index, begin and end of its offsets, and its position, normal and tangent without any shapes
        layout(set = 0, binding = 2, std430) restrict readonly buffer Moved { uint data[]; } moved;
        // godot's format: all positions, then all normals and tangents
        layout(set = 0, binding = 3, std430) restrict writeonly buffer Vertices { uint data[]; } vertices;

        layout(push_constant, std430) uniform Constants
        {
            uint moved_count;
            uint vertex_count;
            uint direction_stride;
            bool write_normals;
            bool write_tangents;
            uint offset_stride;
            uint padding0;
            uint padding1;
        };

        vec3 read(uint at) { return uintBitsToFloat(uvec3(moved.data[at], moved.data[at + 1], moved.data[at + 2])); }

        vec2 octahedron(vec3 v)
        {
            v /= abs(v.x) + abs(v.y) + abs(v.z);
            vec2 folded = (1.0 - abs(v.yx)) * mix(vec2(-1.0), vec2(1.0), greaterThanEqual(v.xy, vec2(0.0)));
            return (v.z >= 0.0 ? v.xy : folded) * 0.5 + 0.5;
        }

        // shapes can cancel a direction out completely
        vec3 direction(vec3 v, vec3 fallback)
        {
            if (dot(v, v) > 1e-12) return normalize(v);
            return dot(fallback, fallback) > 1e-12 ? normalize(fallback) : vec3(0.0, 0.0, 1.0);
        }

        void main()
        {
            if (gl_GlobalInvocationID.x >= moved_count) return;
            uint at = gl_GlobalInvocationID.x * 13;
            uint vertex = moved.data[at];
            vec3 position = read(at + 3);
            vec3 normal = read(at + 6);
            vec3 tangent = read(at + 9);
            for (uint i = moved.data[at + 1]; i < moved.data[at + 2]; i++)
            {
                uint o = i * offset_stride;
                float weight = weights.data[offsets.data[o]];
                if (weight == 0.0) continue;
                position += uintBitsToFloat(uvec3(offsets.data[o + 1], offsets.data[o + 2], offsets.data[o + 3])) * weight;
                if (offset_stride == 4) continue;
                vec2 a = unpackHalf2x16(offsets.data[o + 4]);
                vec2 b = unpackHalf2x16(offsets.data[o + 5]);
                vec2 c = unpackHalf2x16(offsets.data[o + 6]);
                normal += vec3(a, b.x) * weight;
                tangent += vec3(b.y, c) * weight;
            }

            vertices.data[vertex * 3] = floatBitsToUint(position.x);
            vertices.data[vertex * 3 + 1] = floatBitsToUint(position.y);
            vertices.data[vertex * 3 + 2] = floatBitsToUint(position.z);
            uint target = vertex_count * 3 + vertex * direction_stride;
            if (write_normals) vertices.data[target] = packUnorm2x16(octahedron(direction(normal, read(at + 6))));
            if (write_tangents)
            {
                vec2 encoded = octahedron(direction(tangent, read(at + 9)));
                // the sign of the bitangent is in y
                encoded.y = max(encoded.y, 1.0 / 32767.0) * 0.5 + 0.5;
                if (uintBitsToFloat(moved.data[at + 12]) < 0.0) encoded.y = 1.0 - encoded.y;
                uint tangent_data = packUnorm2x16(encoded);
                // the same as (1, 1), but godot takes this one for a compressed mesh
                if (tangent_data == 0xFFFF0000u) tangent_data = 0xFFFFFFFFu;
                vertices.data[target + direction_stride - 1] = tangent_data;
            }
        }
        """;
}
