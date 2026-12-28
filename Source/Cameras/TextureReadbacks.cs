using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Godot;
using Renderite.Godot.Source.SharedMemory;
using Renderite.Shared;

namespace Renderite.Godot.Source.Cameras;

/// <summary>
/// Sends the pixels of render textures to the host when it asks for them (recording videos, sampling colors). These may take a few frames, but
/// have to be answered, the host waits for each one
/// </summary>
public static class TextureReadbacks
{
    //sRGB bytes for all half floats
    private static readonly Lazy<byte[]> ToSrgb = new(() =>
    {
        var table = new byte[ushort.MaxValue + 1];
        for (var i = 0; i < table.Length; i++)
        {
            var value = (float)BitConverter.UInt16BitsToHalf((ushort)i);
            if (!(value > 0f)) continue;
            value = Math.Min(value, 1f);
            table[i] = (byte)MathF.Round(255f * (value <= 0.0031308f ? value * 12.92f : 1.055f * MathF.Pow(value, 1f / 2.4f) - 0.055f));
        }
        return table;
    });

    public static void Start(List<TextureReadbackTask> tasks)
    {
        if (tasks is null) return;
        foreach (var task in tasks)
        {
            var (assetId, id, target, format) = (task.assetId, task.readbackTaskId, task.resultData, task.readbackFormat);
            void Answer(bool success) => RendererManager.Instance.BackgroundMessagingManager.SendCommand(new TextureReadbackResult { assetId = assetId, readbackTaskId = id, success = success });
            try
            {
                //TODO: videos
                if (task.textureType is not TextureReadbackTask.TextureReadbackType.RenderTexture || RenderingServer.GetRenderingDevice() is not { } device)
                {
                    Answer(false);
                    continue;
                }
                var texture = RendererManager.Instance.AssetManager.TextureManager.GetRenderTexture(assetId);
                var size = new Vector2I(texture.Width, texture.Height);
                var hasAlpha = texture.HasAlpha;
                var error = device.TextureGetDataAsync(RenderingServer.TextureGetRdTexture(texture.Rid), 0, Callable.From((byte[] data) =>
                {
                    _ = Task.Run(() =>
                    {
                        var success = false;
                        try
                        {
                            Write(data, size, hasAlpha, format, SharedMemoryAccessor.Instance.AccessData(target));
                            success = true;
                        }
                        catch (Exception ex)
                        {
                            GD.PushError($"Can't read a render texture: {ex}");
                        }
                        Answer(success);
                    });
                }));
                if (error is not Error.Ok) Answer(false);
            }
            catch (Exception ex)
            {
                GD.PushError($"Can't read a render texture: {ex}");
                Answer(false);
            }
        }
    }

    /// <summary>
    /// Unity's renderer starts at the bottom for formats with floating point, but at the top for all others
    /// </summary>
    /// <param name="source">Linear RGBA half floats</param>
    private static void Write(byte[] source, Vector2I size, bool hasAlpha, TextureFormat format, Span<byte> target)
    {
        var count = size.X * size.Y * 4;
        if (source.Length < count * 2) throw new ArgumentException($"{source.Length} bytes are too few for {size}");
        Span<ushort> values = MemoryMarshal.Cast<byte, ushort>(source.AsSpan())[..count];
        if (!hasAlpha)
            for (var i = 3; i < count; i += 4) values[i] = 0x3C00; //1
        if (format is TextureFormat.RGBAHalf or TextureFormat.RGBAFloat)
        {
            var row = size.X * 4;
            for (var y = 0; y < size.Y; y++)
            {
                var from = values.Slice((size.Y - 1 - y) * row, row);
                if (format is TextureFormat.RGBAHalf)
                {
                    from.CopyTo(MemoryMarshal.Cast<byte, ushort>(target).Slice(y * row, row));
                    continue;
                }
                var to = MemoryMarshal.Cast<byte, float>(target).Slice(y * row, row);
                for (var i = 0; i < row; i++) to[i] = (float)BitConverter.UInt16BitsToHalf(from[i]);
            }
            return;
        }
        var table = ToSrgb.Value;
        var bytes = new byte[count];
        for (var i = 0; i < count; i++)
            bytes[i] = (i & 3) == 3 ? (byte)Math.Round(255f * Math.Clamp((float)BitConverter.UInt16BitsToHalf(values[i]), 0f, 1f)) : table[values[i]];
        PixelFormats.Write(bytes, size, format, target, fromTop: true);
    }
}
