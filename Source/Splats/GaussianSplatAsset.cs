using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Renderite.Godot.Source.SharedMemory;
using Renderite.Shared;
using Renderite.Godot.Source.Helpers;

namespace Renderite.Godot.Source.Splats;

/// <summary>
/// A cloud of gaussian splats, stored on the graphics card in the format the host sent it. SplatView.glsl decodes it
/// </summary>
public class GaussianSplatAsset
{
    /// <summary>
    /// Everything that comes from one upload
    /// </summary>
    public class Data
    {
        public int SplatCount;
        //-1 if it isn't encoded
        public int PositionFormat;
        public int RotationFormat = -1;
        public int ScaleFormat;
        public int ColorFormat = -1;
        public int HarmonicsFormat = -1;
        public int HarmonicsIndexes;
        public int ChunkCount;
        /// <summary>
        /// Numbers per splat if the colors aren't encoded: 3 for each spherical harmonic
        /// </summary>
        public int ColorStride;
        /// <summary>
        /// For GaussianColorFormat.BC7
        /// </summary>
        public int ColorTextureId = -1;
        public Rid[] Buffers;

        private Rid _uniformSet;
        private Rid _colorTexture;
        /// <param name="shader">The one that decodes it</param>
        /// <param name="sampler">For the color texture</param>
        /// <param name="placeholder">A texture if there's none</param>
        public Rid GetUniformSet(Rid shader, Rid sampler, Rid placeholder)
        {
            var texture = ColorTextureId < 0 ? null : RendererManager.Instance.AssetManager.TextureManager.Get(IdPacker<TextureAssetType>.Pack(ColorTextureId, TextureAssetType.Texture2D));
            var color = texture is null || !texture.Rid.IsValid ? new Rid() : RenderingServer.TextureGetRdTexture(texture.Rid);
            if (!color.IsValid) color = placeholder;
            var device = SplatShaders.Device;
            if (color == _colorTexture && device.UniformSetIsValid(_uniformSet)) return _uniformSet;
            if (device.UniformSetIsValid(_uniformSet)) device.FreeRid(_uniformSet);
            _colorTexture = color;
            return _uniformSet = device.CreateUniformSet([.. Buffers.Select((buffer, i) => SplatShaders.Uniform(i, buffer)), SplatShaders.Uniform(Buffers.Length, sampler, color)], shader, 0);
        }

        public void Free()
        {
            if (Buffers is null) return;
            foreach (var buffer in Buffers)
                if (buffer.IsValid) SplatShaders.Device.FreeRid(buffer); //the uniform set goes with them
            Buffers = null;
        }
    }

    private volatile Data _current;
    /// <summary>
    /// Null if there's nothing to draw
    /// </summary>
    public Data Current => _current;

    /// <summary>
    /// Called on a messaging thread. Creating buffers there doesn't hold up the main thread, and the old data can still be
    /// drawn until it's finished
    /// </summary>
    /// <returns>Whether the number of splats changed</returns>
    public bool Upload(GaussianSplatUpload upload)
    {
        var changed = upload.splatCount != _splatCount;
        _splatCount = upload.splatCount;
        Data data = null;
        if (!SplatDrawing.IsSupported)
        {
            if (!_unsupportedWarned) GD.PushWarning("Gaussian splats need the Forward+ or Mobile renderer, they aren't shown");
            _unsupportedWarned = true;
        }
        else if (upload.splatCount > 0)
        {
            try
            {
                data = Create(upload);
            }
            catch (Exception ex)
            {
                //the host waits for an answer in any case
                GD.PrintErr($"Can't load gaussian splats: {ex}");
            }
        }
        Replace(data);
        return changed;
    }
    private int _splatCount;
    private static bool _unsupportedWarned;

    private static Data Create(GaussianSplatUpload upload)
    {
        if (upload.splatCount > SplatDrawing.MaxSplats) throw new NotSupportedException($"{upload.splatCount} splats, the limit is {SplatDrawing.MaxSplats}");
        SplatDrawing.StartLoading();
        var data = new Data { SplatCount = upload.splatCount };
        SharedMemoryBufferDescriptor<byte> alphas = default, harmonics = default, chunks = default;
        if (upload is GaussianSplatUploadEncoded encoded)
        {
            data.PositionFormat = (int)encoded.positionsFormat;
            data.RotationFormat = (int)encoded.rotationsFormat;
            data.ScaleFormat = (int)encoded.scalesFormat;
            data.ColorFormat = (int)encoded.colorsFormat;
            data.HarmonicsFormat = (int)encoded.shFormat;
            data.HarmonicsIndexes = encoded.shIndexesOffset;
            data.ChunkCount = encoded.chunkCount;
            data.ColorTextureId = encoded.colorsFormat is GaussianColorFormat.BC7 ? encoded.texture2DtextureAssetId : -1;
            harmonics = encoded.shBuffer;
            chunks = encoded.chunksBuffer;
        }
        else if (upload is GaussianSplatUploadRaw raw)
        {
            alphas = raw.alphasBuffer;
            data.ColorStride = raw.colorsBuffer.length / sizeof(float) / raw.splatCount;
        }
        var buffers = new List<Rid>();
        data.Buffers = [];
        try
        {
            foreach (var descriptor in (SharedMemoryBufferDescriptor<byte>[])[upload.positionsBuffer, upload.rotationsBuffer, upload.scalesBuffer, upload.colorsBuffer, alphas, harmonics, chunks])
            {
                buffers.Add(CreateBuffer(descriptor));
                data.Buffers = [.. buffers];
            }
        }
        catch
        {
            Freed.Enqueue(data);
            throw;
        }
        return data;
    }

    private static Rid CreateBuffer(SharedMemoryBufferDescriptor<byte> descriptor)
    {
        //every binding needs a buffer, this is large enough for one chunk
        if (descriptor.IsEmpty) return SplatShaders.CreateBuffer(64);
        var bytes = SharedMemoryAccessor.Instance.AccessData(descriptor);
        if (bytes.Length % 4 != 0)
        {
            var padded = new byte[(bytes.Length + 3) / 4 * 4];
            bytes.CopyTo(padded);
            bytes = padded;
        }
        var buffer = SplatShaders.Device.StorageBufferCreate((uint)bytes.Length, bytes, 0);
        return buffer.IsValid ? buffer : throw new OutOfMemoryException($"No buffer of {bytes.Length} bytes");
    }

    public void Unload() => Replace(null);

    private void Replace(Data data)
    {
        var old = System.Threading.Interlocked.Exchange(ref _current, data);
        if (old is not null) Freed.Enqueue(old);
    }

    private static readonly ConcurrentQueue<Data> Freed = new();
    /// <summary>
    /// Frees what was replaced since the last frame. Main thread only, while nothing is drawn
    /// </summary>
    public static void FreeReplaced()
    {
        while (Freed.TryDequeue(out var data)) data.Free();
    }
}
