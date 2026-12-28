using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Threading;
using Godot;
using Renderite.Godot.Source.Scene;
using Renderite.Godot.Source.SharedMemory;
using Renderite.Shared;

namespace Renderite.Godot.Source;

/// <summary>
/// Particles and trails, which the host simulates. It sends the data of a system (one buffer) every frame, and waits with the next one until it's
/// been told that this one isn't needed anymore. So the data is converted right away on the messaging thread
/// </summary>
public class RenderBufferManager
{
    private readonly ConcurrentDictionary<int, RenderBuffer<PointData>> _points = new();
    private readonly ConcurrentDictionary<int, RenderBuffer<TrailData>> _trails = new();
    /// <summary>
    /// By LightsBufferRendererState.globalUniqueId
    /// </summary>
    public readonly ConcurrentDictionary<int, LightsBufferInstance> Lights = new();

    //renderers can refer to buffers before the first upload
    public RenderBuffer<PointData> GetPoints(int id) => id < 0 ? null : _points.GetOrAdd(id, _ => new RenderBuffer<PointData>());
    public RenderBuffer<TrailData> GetTrails(int id) => id < 0 ? null : _trails.GetOrAdd(id, _ => new RenderBuffer<TrailData>());

    /// <summary>
    /// Shows what has been uploaded since the last frame. Main thread only
    /// </summary>
    public void ApplyUploads()
    {
        RenderBuffer<PointData>.ApplyUploads();
        RenderBuffer<TrailData>.ApplyUploads();
        foreach (var lights in Lights.Values) lights.ApplySubmission();
    }

    public void Handle(RendererCommand command)
    {
        switch (command)
        {
            //the host stops sending a buffer for good if it never gets the answer, and expects exactly one
            case PointRenderBufferUpload upload:
                try
                {
                    GetPoints(upload.assetId)?.Upload(data => data.Convert(upload));
                }
                finally
                {
                    RendererManager.Instance.BackgroundMessagingManager.SendCommand(new PointRenderBufferConsumed { assetId = upload.assetId });
                    PackerMemoryPool.Instance.Return(upload);
                }
                break;
            case TrailRenderBufferUpload upload:
                try
                {
                    GetTrails(upload.assetId)?.Upload(data => data.Convert(upload));
                }
                finally
                {
                    RendererManager.Instance.BackgroundMessagingManager.SendCommand(new TrailRenderBufferConsumed { assetId = upload.assetId });
                    PackerMemoryPool.Instance.Return(upload);
                }
                break;
            case LightsBufferRendererSubmission submission:
                try
                {
                    if (Lights.TryGetValue(submission.lightsBufferUniqueId, out var lights)) lights.Submit(submission);
                }
                finally
                {
                    RendererManager.Instance.BackgroundMessagingManager.SendCommand(new LightsBufferRendererConsumed { globalUniqueId = submission.lightsBufferUniqueId });
                    PackerMemoryPool.Instance.Return(submission);
                }
                break;
            case PointRenderBufferUnload unload:
                if (_points.TryRemove(unload.assetId, out var points)) points.Unload();
                PackerMemoryPool.Instance.Return(unload);
                break;
            case TrailRenderBufferUnload unload:
                if (_trails.TryRemove(unload.assetId, out var trails)) trails.Unload();
                PackerMemoryPool.Instance.Return(unload);
                break;
        }
    }
}

/// <summary>
/// The latest data of one buffer. Can have several renderers
/// </summary>
public class RenderBuffer<T> where T : class, new()
{
    /// <summary>
    /// Null before the first upload and after unloading. Main thread only
    /// </summary>
    public T Data { get; private set; }
    /// <summary>
    /// Raised on the main thread
    /// </summary>
    public event Action Changed;

    //the data goes around: filled on the messaging thread, shown on the main thread, and then filled again
    private T _uploaded;
    private T _unused;
    private volatile bool _unloaded;
    private static readonly ConcurrentQueue<RenderBuffer<T>> Uploads = new();

    public void Upload(Action<T> convert)
    {
        var data = Interlocked.Exchange(ref _unused, null) ?? new T();
        convert(data);
        //if the last one hasn't been shown yet it's too late for it
        if (Interlocked.Exchange(ref _uploaded, data) is { } skipped) Interlocked.Exchange(ref _unused, skipped);
        else Uploads.Enqueue(this);
    }
    public void Unload()
    {
        _unloaded = true;
        Uploads.Enqueue(this);
    }

    public static void ApplyUploads()
    {
        while (Uploads.TryDequeue(out var buffer)) buffer.Apply();
    }
    private void Apply()
    {
        var data = Interlocked.Exchange(ref _uploaded, null);
        if (_unloaded) data = null;
        else if (data is null) return;
        if (Data is not null) Interlocked.Exchange(ref _unused, Data);
        Data = data;
        Changed?.Invoke();
    }
}

/// <summary>
/// Particles in the layout of a godot MultiMesh. The matrix is made of the position, rotation and size in the node's space, and the custom data
/// of the frame and the size of the texture sheet. What depends on the camera is done by the shader (ResoniteParticles.gdshaderinc)
/// </summary>
public class PointData
{
    public const int Stride = 20;

    /// <summary>
    /// Can be longer than needed, godot only takes all of it at once
    /// </summary>
    public float[] Buffer = [];
    public int Capacity => Buffer.Length / Stride;
    public int Count;
    /// <summary>
    /// Around the positions only
    /// </summary>
    public Aabb Bounds;
    /// <summary>
    /// Length of the largest size vector
    /// </summary>
    public float MaxSize;
    public bool HasFrames;
    /// <summary>
    /// Whether any size isn't the same in all directions
    /// </summary>
    public bool Stretched;

    public void Convert(PointRenderBufferUpload upload)
    {
        Count = 0;
        Bounds = default;
        MaxSize = 0;
        HasFrames = false;
        Stretched = false;
        if (upload.IsEmpty || upload.count <= 0) return;

        var data = SharedMemoryAccessor.Instance.AccessData(upload.buffer);
        var count = upload.count;
        var positions = MemoryMarshal.Cast<byte, Vector3>(data[upload.positionsOffset..])[..count];
        var rotations = MemoryMarshal.Cast<byte, Quaternion>(data[upload.rotationsOffset..])[..count];
        var sizes = MemoryMarshal.Cast<byte, Vector3>(data[upload.sizesOffset..])[..count];
        var colors = MemoryMarshal.Cast<byte, Vector4>(data[upload.colorsOffset..])[..count];
        var grid = upload.frameGridSize;
        HasFrames = upload.frameIndexesOffset >= 0 && grid.x > 0 && grid.y > 0 && (grid.x > 1 || grid.y > 1);
        var frames = HasFrames ? MemoryMarshal.Cast<byte, ushort>(data[upload.frameIndexesOffset..])[..count] : default;

        Buffer = Resize(Buffer, count, Stride);
        var min = Vector3.Inf;
        var max = -Vector3.Inf;
        var target = Buffer.AsSpan();
        for (var i = 0; i < count; i++)
        {
            var position = positions[i];
            position.X = -position.X;
            var size = sizes[i].Abs();
            //one bad particle would make all of them disappear
            if (!position.IsFinite() || !size.IsFinite()) (position, size) = (i > 0 ? min : Vector3.Zero, Vector3.Zero);
            min = min.Min(position);
            max = max.Max(position);
            MaxSize = Mathf.Max(MaxSize, size.LengthSquared());
            var largest = Mathf.Max(size.X, Mathf.Max(size.Y, size.Z));
            Stretched |= size.X < largest * 0.999f || size.Y < largest * 0.999f || size.Z < largest * 0.999f;
            //the shader needs the inverse of the matrix
            size = size.Max(Vector3.One * Mathf.Max(largest * 1e-3f, 1e-6f));

            //mirrored like in TransformHelpers.ToGodot
            var (x, y, z, w) = (rotations[i].X, -rotations[i].Y, -rotations[i].Z, rotations[i].W);
            var lengthSquared = x * x + y * y + z * z + w * w;
            if (!(lengthSquared > 1e-12f) || !float.IsFinite(lengthSquared)) (x, y, z, w, lengthSquared) = (0, 0, 0, 1, 1);
            var s = 2f / lengthSquared;

            var instance = target.Slice(i * Stride, Stride);
            instance[0] = (1 - s * (y * y + z * z)) * size.X;
            instance[1] = s * (x * y - w * z) * size.Y;
            instance[2] = s * (x * z + w * y) * size.Z;
            instance[3] = position.X;
            instance[4] = s * (x * y + w * z) * size.X;
            instance[5] = (1 - s * (x * x + z * z)) * size.Y;
            instance[6] = s * (y * z - w * x) * size.Z;
            instance[7] = position.Y;
            instance[8] = s * (x * z - w * y) * size.X;
            instance[9] = s * (y * z + w * x) * size.Y;
            instance[10] = (1 - s * (x * x + y * y)) * size.Z;
            instance[11] = position.Z;
            var color = colors[i];
            instance[12] = LinearColors[ToByte(color.X)];
            instance[13] = LinearColors[ToByte(color.Y)];
            instance[14] = LinearColors[ToByte(color.Z)];
            instance[15] = ToByte(color.W) / 255f;
            instance[16] = HasFrames ? frames[i] : 0;
            instance[17] = grid.x;
            instance[18] = grid.y;
            instance[19] = 0;
        }
        MaxSize = Mathf.Sqrt(MaxSize);
        Bounds = new Aabb(min, max - min);
        Count = count;
    }

    /// <summary>
    /// Unity stores particle colors with 8 bits, without HDR
    /// </summary>
    public static byte ToByte(float value) => value > 0f ? value >= 1f ? (byte)255 : (byte)(value * 255f + 0.5f) : (byte)0;
    private static readonly float[] LinearColors = MakeLinearColors();
    private static float[] MakeLinearColors()
    {
        var colors = new float[256];
        for (var i = 0; i < colors.Length; i++) colors[i] = new Color(i / 255f, 0, 0).SrgbToLinear().R;
        return colors;
    }

    /// <summary>
    /// Keeps room for more, so there aren't new buffers all the time while the count changes, but not much more than needed
    /// </summary>
    public static float[] Resize(float[] buffer, int count, int stride)
    {
        var capacity = buffer.Length / stride;
        if (count <= capacity && (capacity <= 64 || count > capacity / 4)) return buffer;
        return new float[Mathf.Max(Mathf.NearestPo2(count), 16) * stride];
    }
}

/// <summary>
/// Trails as vertices of one long strip, two for each point. Each trail starts and ends with a point without a width, so what connects it to the
/// next one can't be seen. The shader moves the vertices to the sides, for which it needs the neighbors
/// </summary>
public class TrailData
{
    //positions, and the attributes in godot's order: color (4 bytes), uv, 4 custom vectors
    public const int VertexStride = 3;
    public const int AttributeStride = 1 + 2 + 4 * 4;

    public float[] Vertices = [];
    public float[] Attributes = [];
    /// <summary>
    /// In points
    /// </summary>
    public int Capacity => Vertices.Length / (VertexStride * 2);
    public Aabb Bounds;
    public float MaxSize;
    public int Count;

    private Vector3[] _positions = [];
    private float[] _lengths = [];

    public void Convert(TrailRenderBufferUpload upload)
    {
        Count = 0;
        Bounds = default;
        MaxSize = 0;
        _measured = false;
        if (upload.IsEmpty || upload.trailsCount <= 0 || upload.trailPointCount <= 0) return;

        var data = SharedMemoryAccessor.Instance.AccessData(upload.buffer);
        var trails = MemoryMarshal.Cast<byte, TrailOffset>(data[upload.trailsOffset..])[..upload.trailsCount];
        var positions = MemoryMarshal.Cast<byte, Vector3>(data[upload.positionsOffset..])[..upload.trailPointCount];
        var colors = MemoryMarshal.Cast<byte, Vector4>(data[upload.colorsOffset..])[..upload.trailPointCount];
        var sizes = MemoryMarshal.Cast<byte, float>(data[upload.sizesOffset..])[..upload.trailPointCount];

        var count = 0;
        var longest = 0;
        foreach (var trail in trails)
        {
            longest = Mathf.Max(longest, trail.count);
            if (trail.count > 1) count += trail.count + 2;
        }
        if (count == 0) return;
        if (_positions.Length < longest)
        {
            _positions = new Vector3[longest];
            _lengths = new float[longest];
        }
        Vertices = PointData.Resize(Vertices, count, VertexStride * 2);
        if (Attributes.Length != Capacity * AttributeStride * 2) Attributes = new float[Capacity * AttributeStride * 2];

        var min = Vector3.Inf;
        var max = -Vector3.Inf;
        var point = 0;
        //unity draws from the last trail to the first, and from the last point to the first
        for (var t = trails.Length - 1; t >= 0; t--)
        {
            ref var trail = ref trails[t];
            if (trail.count < 2) continue;
            var last = trail.count - 1;
            var length = 0f;
            for (var i = 0; i <= last; i++)
            {
                var position = positions[trail.GetIndex(last - i)];
                position.X = -position.X;
                if (!position.IsFinite()) position = i > 0 ? _positions[i - 1] : Vector3.Zero;
                min = min.Min(position);
                max = max.Max(position);
                if (i > 0) length += position.DistanceTo(_positions[i - 1]);
                _positions[i] = position;
                _lengths[i] = length;
            }
            for (var i = -1; i <= last + 1; i++)
            {
                var clamped = Mathf.Clamp(i, 0, last);
                var index = trail.GetIndex(last - clamped);
                var size = i == clamped && float.IsFinite(sizes[index]) ? Mathf.Max(sizes[index], 0f) : 0f;
                MaxSize = Mathf.Max(MaxSize, size);
                var color = colors[index];
                //not converted to linear, unlike the color of particles
                var packed = PointData.ToByte(color.X) | PointData.ToByte(color.Y) << 8 | PointData.ToByte(color.Z) << 16 | PointData.ToByte(color.W) << 24;
                for (var side = 0; side < 2; side++)
                {
                    var vertex = Vertices.AsSpan((point * 2 + side) * VertexStride, VertexStride);
                    Write(vertex, _positions[clamped]);
                    var attributes = Attributes.AsSpan((point * 2 + side) * AttributeStride, AttributeStride);
                    attributes[0] = BitConverter.Int32BitsToSingle(packed);
                    attributes[1] = longest + 1;
                    attributes[2] = 1 - side + (last + 1 < longest && i < 3 ? 2 : 0); //see TrailSide
                    Write(attributes[3..], _positions[Mathf.Clamp(i - 2, 0, last)]);
                    attributes[6] = size;
                    Write(attributes[7..], _positions[Mathf.Clamp(i - 1, 0, last)]);
                    attributes[10] = _lengths[clamped];
                    Write(attributes[11..], _positions[Mathf.Clamp(i + 1, 0, last)]);
                    attributes[14] = length;
                    Write(attributes[15..], _positions[Mathf.Clamp(i + 2, 0, last)]);
                    //unity fills shorter trails up to the longest one at their end
                    attributes[18] = i < 0 ? 0 : longest - last + i;
                }
                point++;
            }
        }
        //the rest of the strip collapses into its last point, which has no width
        for (var i = point * 2; i < Capacity * 2; i++)
        {
            Vertices.AsSpan((point * 2 - 1) * VertexStride, VertexStride).CopyTo(Vertices.AsSpan(i * VertexStride));
            Attributes.AsSpan((point * 2 - 1) * AttributeStride, AttributeStride).CopyTo(Attributes.AsSpan(i * AttributeStride));
        }
        Bounds = new Aabb(min, max - min);
        Count = point;
    }

    private bool _measured;
    /// <summary>
    /// Unity measures the trails with the scale of the node. This only makes a difference if it isn't uniform
    /// </summary>
    public void Measure(Basis basis)
    {
        var scale = new Vector3(basis.Column0.Length(), basis.Column1.Length(), basis.Column2.Length());
        var average = (scale.X + scale.Y + scale.Z) / 3f;
        var uniform = average <= 0f || (scale / average).IsEqualApprox(Vector3.One);
        if (uniform && !_measured) return;
        _measured = !uniform;
        //the shader multiplies with the average
        if (uniform) basis = Basis.Identity;
        else basis = basis.Scaled(Vector3.One / average);

        var length = 0f;
        for (var i = 0; i < Count; i++)
        {
            var attributes = Attributes.AsSpan(i * 2 * AttributeStride, AttributeStride * 2);
            if (attributes[18] == 0f) length = 0f; //before the first point
            else length += (basis * (new Vector3(Vertices[i * 6], Vertices[i * 6 + 1], Vertices[i * 6 + 2]) - new Vector3(attributes[7], attributes[8], attributes[9]))).Length();
            attributes[10] = attributes[AttributeStride + 10] = length;
        }
        for (var i = Count - 1; i >= 0; i--)
        {
            var attributes = Attributes.AsSpan(i * 2 * AttributeStride, AttributeStride * 2);
            if (i == Count - 1 || Attributes[(i + 1) * 2 * AttributeStride + 18] == 0f) length = attributes[10];
            attributes[14] = attributes[AttributeStride + 14] = length;
        }
    }
    private static void Write(Span<float> target, Vector3 value)
    {
        target[0] = value.X;
        target[1] = value.Y;
        target[2] = value.Z;
    }
}
