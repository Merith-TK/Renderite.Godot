using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Godot;
using Renderite.Godot.Source.Helpers;
using Renderite.Shared;

namespace Renderite.Godot.Source.Cameras;

public static class PixelFormats
{
    /// <summary>
    /// Writes a picture in the layout of unity's Texture2D.GetRawTextureData, which starts at the bottom, unless fromTop is set
    /// </summary>
    /// <param name="source">RGBA, 8 bits each, from top to bottom</param>
    public static unsafe void Write(byte[] source, Vector2I size, TextureFormat format, Span<byte> target, bool fromTop = false)
    {
        int width = size.X, height = size.Y;
        if (source.Length < width * height * 4) throw new ArgumentException($"{source.Length} bytes are too few for {width}x{height}");
        var bytes = format.GetBytesPerPixel();
        switch (format)
        {
            case TextureFormat.RGBA32 or TextureFormat.ARGB32 or TextureFormat.BGRA32 or TextureFormat.RGB24:
                break;
            case TextureFormat.RGB565 or TextureFormat.RGBAHalf or TextureFormat.RGBAFloat:
                {
                    var image = Image.CreateFromData(width, height, false, Image.Format.Rgba8, source);
                    //floating point formats have linear colors
                    if (format is not TextureFormat.RGB565) image.SrgbToLinear();
                    image.Convert(format.ToGodot());
                    var data = image.GetData();
                    for (var y = 0; y < height; y++) data.AsSpan(y * width * bytes, width * bytes).CopyTo(target[((fromTop ? y : height - 1 - y) * width * bytes)..]);
                    return;
                }
            default:
                throw new NotSupportedException($"pictures in the format {format} aren't supported");
        }
        if (target.Length < width * height * bytes) throw new ArgumentException($"{target.Length} bytes are too few for {width}x{height} {format}");
        fixed (byte* start = target)
        {
            var output = start;
            Parallel.For(0, height, y =>
            {
                var row = source.AsSpan(y * width * 4, width * 4);
                var result = new Span<byte>(output + (long)(fromTop ? y : height - 1 - y) * width * bytes, width * bytes);
                if (format is TextureFormat.RGBA32)
                {
                    row.CopyTo(result);
                    return;
                }
                if (format is TextureFormat.RGB24)
                {
                    for (int from = 0, to = 0; from < row.Length; from += 4, to += 3)
                    {
                        result[to] = row[from];
                        result[to + 1] = row[from + 1];
                        result[to + 2] = row[from + 2];
                    }
                    return;
                }
                var pixels = MemoryMarshal.Cast<byte, uint>(row);
                var results = MemoryMarshal.Cast<byte, uint>(result);
                if (format is TextureFormat.ARGB32)
                    for (var x = 0; x < pixels.Length; x++) results[x] = uint.RotateLeft(pixels[x], 8);
                else
                    for (var x = 0; x < pixels.Length; x++) results[x] = pixels[x] & 0xFF00FF00 | (pixels[x] & 0xFF) << 16 | pixels[x] >> 16 & 0xFF;
            });
        }
    }
}
