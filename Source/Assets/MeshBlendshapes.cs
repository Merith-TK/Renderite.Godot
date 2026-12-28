using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Godot;
using Renderite.Shared;
using Array = Godot.Collections.Array;

namespace Renderite.Godot.Source;

/// <summary>
/// The blendshapes of an uploaded mesh. Godot's own ones aren't used: they need every vertex of every shape in memory (gigabytes
/// for some avatars), have no frames, and store normals and tangents as directions, so their offsets lose their length. Here
/// only the vertices a shape moves are kept, and a compute shader adds them to a copy of the mesh, see DeformedMesh
/// </summary>
public class MeshBlendshapes
{
    private readonly struct Frame(float weight, int slot, Vector3 min, Vector3 max)
    {
        public readonly float Weight = weight;
        /// <summary>
        /// Index in the weights that the shader gets
        /// </summary>
        public readonly int Slot = slot;
        //bounds of the position offsets
        public readonly Vector3 Min = min, Max = max;
    }

    private readonly List<List<Frame>> _shapes = [];
    public int Count => _shapes.Count;
    /// <summary>
    /// Number of frames of all shapes together
    /// </summary>
    public int FrameCount { get; private set; }

    private readonly bool _hasNormals;
    private readonly bool _hasTangents;
    private readonly int _vertexCount;
    //where the offsets of each vertex begin, and as the last one where they end
    private int[] _starts;
    /// <summary>
    /// For each offset the frame it belongs to and its position, and if there are any normals or tangents these too, as half floats
    /// </summary>
    public Rid OffsetsBuffer { get; private set; }
    public int OffsetCount => _starts[^1];

    //offsets smaller than this are left out, like in unity
    private const float Threshold = 1e-5f;

    private int Stride => _hasNormals || _hasTangents ? 7 : 4;

    /// <summary>
    /// Null if the mesh has no blendshapes, or if they can't be used
    /// </summary>
    public static MeshBlendshapes Read(MeshBuffer buffer)
    {
        if (buffer.BlendshapeBufferCount == 0 || buffer.VertexCount == 0 || RenderingServer.GetRenderingDevice() is null) return null;
        return new MeshBlendshapes(buffer);
    }

    private MeshBlendshapes(MeshBuffer buffer)
    {
        _vertexCount = buffer.VertexCount;
        _hasNormals = buffer.BlendshapeBuffers.Any(i => i.dataFlags.HasFlag(BlendshapeDataFlags.Normals));
        _hasTangents = buffer.BlendshapeBuffers.Any(i => i.dataFlags.HasFlag(BlendshapeDataFlags.Tangets));

        var source = buffer.GetBlendshapeBuffer<Vector3>();
        var offset = 0;
        var shapeIndices = new Dictionary<int, int>();
        //which vertices each frame moves, and where its data is
        var frames = new List<(int[] vertices, int positions, int normals, int tangents)>();
        _starts = new int[_vertexCount + 1];
        var moved = new List<int>();
        foreach (var descriptor in buffer.BlendshapeBuffers)
        {
            int Next(BlendshapeDataFlags flag)
            {
                if (!descriptor.dataFlags.HasFlag(flag)) return -1;
                offset += _vertexCount;
                return offset - _vertexCount;
            }
            var data = (vertices: (int[])null, positions: Next(BlendshapeDataFlags.Positions), normals: Next(BlendshapeDataFlags.Normals), tangents: Next(BlendshapeDataFlags.Tangets));

            //unity numbers the shapes in the order they're added
            if (!shapeIndices.TryGetValue(descriptor.blendshapeIndex, out var index))
            {
                shapeIndices[descriptor.blendshapeIndex] = index = _shapes.Count;
                _shapes.Add([]);
            }
            var shape = _shapes[index];
            if (shape.Count > 0 && !(descriptor.frameWeight > shape[^1].Weight)) continue; //unity refuses these

            var positions = Slice(source, data.positions);
            var normals = Slice(source, data.normals);
            var tangents = Slice(source, data.tangents);
            Vector3 min = Vector3.Zero, max = Vector3.Zero;
            moved.Clear();
            for (var i = 0; i < _vertexCount; i++)
            {
                if (!(IsMoved(positions, i) || IsMoved(normals, i) || IsMoved(tangents, i))) continue;
                moved.Add(i);
                _starts[i + 1]++;
                if (positions.IsEmpty) continue;
                var position = FlipX(positions[i]);
                min = min.Min(position);
                max = max.Max(position);
            }
            shape.Add(new Frame(descriptor.frameWeight, frames.Count, min, max));
            data.vertices = moved.ToArray();
            frames.Add(data);
        }
        FrameCount = frames.Count;
        for (var i = 0; i < _vertexCount; i++) _starts[i + 1] += _starts[i];

        if (OffsetCount == 0) return;
        var stride = Stride;
        var offsets = new uint[OffsetCount * stride];
        var next = _starts.AsSpan(0, _vertexCount).ToArray();
        for (var slot = 0; slot < frames.Count; slot++)
        {
            var positions = Slice(source, frames[slot].positions);
            var normals = Slice(source, frames[slot].normals);
            var tangents = Slice(source, frames[slot].tangents);
            foreach (var vertex in frames[slot].vertices)
            {
                var target = offsets.AsSpan(next[vertex]++ * stride, stride);
                target[0] = (uint)slot;
                var position = positions.IsEmpty ? Vector3.Zero : FlipX(positions[vertex]);
                target[1] = BitConverter.SingleToUInt32Bits(position.X);
                target[2] = BitConverter.SingleToUInt32Bits(position.Y);
                target[3] = BitConverter.SingleToUInt32Bits(position.Z);
                if (stride == 4) continue;
                var normal = normals.IsEmpty ? Vector3.Zero : FlipX(normals[vertex]);
                var tangent = tangents.IsEmpty ? Vector3.Zero : FlipX(tangents[vertex]);
                target[4] = PackHalf(normal.X, normal.Y);
                target[5] = PackHalf(normal.Z, tangent.X);
                target[6] = PackHalf(tangent.Y, tangent.Z);
            }
        }
        OffsetsBuffer = DeformedMesh.CreateBuffer<uint>(offsets);
    }

    private Span<Vector3> Slice(Span<Vector3> source, int start) => start < 0 ? default : source.Slice(start, _vertexCount);
    private static bool IsMoved(Span<Vector3> offsets, int index) => !offsets.IsEmpty && offsets[index].LengthSquared() > Threshold * Threshold;
    private static Vector3 FlipX(Vector3 value) => new(-value.X, value.Y, value.Z);
    private static uint PackHalf(float x, float y) => BitConverter.HalfToUInt16Bits((Half)x) | (uint)BitConverter.HalfToUInt16Bits((Half)y) << 16;

    /// <summary>
    /// Converts the weights of the shapes to how much of each frame to add, exactly like unity: between zero and the first
    /// frame, between two frames, or beyond the last one. They aren't limited, so negative weights are possible too
    /// </summary>
    /// <param name="target">One for each frame</param>
    /// <returns>Whether any isn't zero</returns>
    public bool GetFrameWeights(Dictionary<int, float> weights, float[] target)
    {
        System.Array.Clear(target);
        var any = false;
        foreach (var (index, weight) in weights)
        {
            if (index < 0 || index >= _shapes.Count || !float.IsFinite(weight)) continue;
            var frames = _shapes[index];
            var first = frames[0];
            if (frames.Count == 1 || weight < first.Weight || weight == 0f && first.Weight == 0f)
            {
                //a first frame at zero gives NaN in unity, which hides the mesh. here it does nothing
                if (first.Weight != 0f) target[first.Slot] = weight / first.Weight;
            }
            else
            {
                var next = 1;
                while (next < frames.Count - 1 && weight > frames[next].Weight) next++;
                var previous = frames[next - 1];
                var position = (weight - previous.Weight) / (frames[next].Weight - previous.Weight);
                //beyond the last frame it's exaggerated, but the one before isn't subtracted
                target[previous.Slot] = Mathf.Max(1f - position, 0f);
                target[frames[next].Slot] = position;
            }
        }
        foreach (var weight in target) any |= weight != 0f;
        return any;
    }

    /// <summary>
    /// Makes bounds large enough for the shapes at these frame weights
    /// </summary>
    public Aabb Expand(Aabb bounds, float[] frameWeights)
    {
        Vector3 min = Vector3.Zero, max = Vector3.Zero;
        foreach (var shape in _shapes)
            foreach (var frame in shape)
            {
                var weight = frameWeights[frame.Slot];
                if (weight == 0f) continue;
                Vector3 a = frame.Min * weight, b = frame.Max * weight;
                min += a.Min(b);
                max += a.Max(b);
            }
        return new Aabb(bounds.Position + min, bounds.Size + max - min);
    }

    /// <summary>
    /// Everything the shader needs to know about the vertices of a surface that shapes move, see DeformedMesh.ShaderCode
    /// </summary>
    /// <param name="arrays">The surface</param>
    /// <param name="sources">The vertex of the uploaded mesh that each of the surface's comes from</param>
    public uint[] GetMovedVertices(Array arrays, Func<int, int> sources)
    {
        var positions = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var normals = arrays[(int)Mesh.ArrayType.Normal].VariantType is Variant.Type.Nil ? null : arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        var tangents = arrays[(int)Mesh.ArrayType.Tangent].VariantType is Variant.Type.Nil ? null : arrays[(int)Mesh.ArrayType.Tangent].AsFloat32Array();
        var moved = new List<uint>();
        for (var i = 0; i < positions.Length; i++)
        {
            var source = sources(i);
            if (_starts[source] == _starts[source + 1]) continue;
            void Add(float value) => moved.Add(BitConverter.SingleToUInt32Bits(value));
            moved.Add((uint)i);
            moved.Add((uint)_starts[source]);
            moved.Add((uint)_starts[source + 1]);
            var position = positions[i];
            Add(position.X); Add(position.Y); Add(position.Z);
            var normal = normals?[i] ?? Vector3.Zero;
            Add(normal.X); Add(normal.Y); Add(normal.Z);
            for (var j = 0; j < 4; j++) Add(tangents?[i * 4 + j] ?? 0f);
        }
        return CollectionsMarshal.AsSpan(moved).ToArray();
    }
    public const int MovedVertexSize = 13;

    public bool HasNormals => _hasNormals;
    public bool HasTangents => _hasTangents;

    private readonly HashSet<DeformedMesh> _meshes = [];
    private DeformedMesh _spare;

    /// <summary>
    /// Prepares the copy for the first renderer, called on the thread of the upload
    /// </summary>
    public void Prepare(MeshAsset.ISurfaceSource source, MeshVariant variant) => _spare = new DeformedMesh(this, source, variant);

    /// <summary>
    /// A copy of the mesh that can be deformed. Freed with this, or earlier with Release. Main thread only
    /// </summary>
    public DeformedMesh Acquire(MeshAsset.ISurfaceSource source, MeshVariant variant)
    {
        var mesh = Interlocked.Exchange(ref _spare, null);
        if (mesh is not null && mesh.Variant != variant)
        {
            mesh.Free();
            mesh = null;
        }
        mesh ??= new DeformedMesh(this, source, variant);
        _meshes.Add(mesh);
        return mesh;
    }
    public void Release(DeformedMesh mesh)
    {
        if (_meshes.Remove(mesh)) mesh.Free();
    }
    public void Free()
    {
        foreach (var mesh in _meshes) mesh.Free();
        _meshes.Clear();
        Interlocked.Exchange(ref _spare, null)?.Free();
        DeformedMesh.FreeBuffer(OffsetsBuffer);
        OffsetsBuffer = default;
    }
}
