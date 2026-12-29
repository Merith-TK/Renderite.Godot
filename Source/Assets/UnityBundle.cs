using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Renderite.Godot.Source.Helpers;

namespace Renderite.Godot.Source;

/// <summary>
/// Looks for the path of a shader in one of unity's AssetBundles ("UnityFS"), that's all we need from them. The files come from the
/// host's cache and can be damaged, so every size in them is checked before it's used
/// </summary>
public static class UnityBundle
{
    //the largest one seen until now has 2.5 MB when unpacked
    private const int MaxFileSize = 16 << 20, MaxInfoSize = 1 << 20, MaxUnpackedSize = 16 << 20, MaxPathLength = 512, MaxPaths = 64;
    private const int Step = 1 << 14;

    private ref struct Reader(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _data = data;
        public int Position { get; private set; }

        public ReadOnlySpan<byte> Bytes(int count)
        {
            if (count < 0 || count > _data.Length - Position) throw new EndOfStreamException("the file is cut off");
            var result = _data.Slice(Position, count);
            Position += count;
            return result;
        }
        public uint UInt32() => BinaryPrimitives.ReadUInt32BigEndian(Bytes(4));
        public ushort UInt16() => BinaryPrimitives.ReadUInt16BigEndian(Bytes(2));
        public void SkipText()
        {
            var length = _data[Position..].IndexOf((byte)0);
            Bytes(length < 0 ? int.MaxValue : length + 1);
        }
        public void Align() => Bytes(-Position & 15);
    }

    private static int Limited(uint size, int maximum) =>
        size <= maximum ? (int)size : throw new InvalidDataException("the file is damaged or far too large");

    /// <summary>
    /// The first path ending with ".shader" that accept agrees with, or null. Throws IOExceptions and InvalidDataExceptions
    /// </summary>
    public static string FindShaderPath(string file, Predicate<string> accept)
    {
        byte[] data;
        using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            data = new byte[Limited((uint)Math.Min(stream.Length, uint.MaxValue), MaxFileSize)];
            stream.ReadExactly(data);
        }
        return FindShaderPath(data, accept);
    }

    public static string FindShaderPath(byte[] data, Predicate<string> accept)
    {
        if (!data.AsSpan().StartsWith("UnityFS\0"u8)) throw new InvalidDataException("not a unity file");
        var reader = new Reader(data);
        reader.SkipText();
        var version = reader.UInt32();
        reader.SkipText();
        reader.SkipText();
        reader.Bytes(8);
        var packedInfoSize = Limited(reader.UInt32(), MaxInfoSize);
        var infoSize = Limited(reader.UInt32(), MaxInfoSize);
        var flags = reader.UInt32();
        if (version >= 7) reader.Align();

        var infoStart = reader.Position;
        if ((flags & 0x80) != 0) infoStart = data.Length - packedInfoSize; //at the end of the file
        else reader.Bytes(packedInfoSize);
        if (infoStart < 0) throw new EndOfStreamException("the file is cut off");
        var position = reader.Position;

        var info = new Reader(Unpack(flags, data, infoStart, packedInfoSize, infoSize));
        info.Bytes(16);
        var blocks = Limited(info.UInt32(), infoSize / 10);

        var search = new Search(accept);
        for (var i = 0; i < blocks; i++)
        {
            var size = Limited(info.UInt32(), MaxUnpackedSize - search.Length);
            var packedSize = Limited(info.UInt32(), data.Length - position);
            var blockFlags = info.UInt16();
            string path = null;
            if ((blockFlags & 63) == 1)
            {
                //the path is often near the start, so don't unpack more than needed
                var decoder = StartLzma(data, position, packedSize, size);
                for (var end = Step; path is null; end += Step)
                {
                    var done = decoder.Output.Length;
                    decoder.DecodeUntil(end);
                    path = search.Add(decoder.Output[done..]);
                    if (decoder.Finished) break;
                }
            }
            else path = search.Add(Unpack(blockFlags, data, position, packedSize, size));
            if (path is not null) return path;
            position += packedSize;
        }
        return null;
    }

    private static LzmaDecoder StartLzma(byte[] data, int start, int packedSize, int size)
    {
        if (packedSize < 5) throw new EndOfStreamException("the file is cut off");
        return new LzmaDecoder(data.AsSpan(start, 5), data, start + 5, start + packedSize, size);
    }

    private static ReadOnlySpan<byte> Unpack(uint flags, byte[] data, int start, int packedSize, int size)
    {
        var packed = data.AsSpan(start, packedSize);
        switch (flags & 63)
        {
            case 0:
                return packed;
            case 1:
                var decoder = StartLzma(data, start, packedSize, size);
                decoder.DecodeUntil(size);
                return decoder.Output;
            case 2 or 3:
                return UnpackLz4(packed, size);
            default:
                throw new InvalidDataException("unknown compression");
        }
    }

    private static byte[] UnpackLz4(ReadOnlySpan<byte> packed, int size)
    {
        //it can't get more than 255 times smaller, don't believe larger sizes
        if (size > packed.Length * 255L) throw new InvalidDataException("the file is damaged");
        var output = new byte[size];
        var reader = new Reader(packed);
        var length = 0;
        while (reader.Position < packed.Length)
        {
            var token = reader.Bytes(1)[0];
            var literals = reader.Bytes(Lz4Length(ref reader, token >> 4, size));
            if (literals.Length > size - length) throw new InvalidDataException("the file is damaged");
            literals.CopyTo(output.AsSpan(length));
            length += literals.Length;
            if (reader.Position == packed.Length) break; //the last part has no match

            var distance = BinaryPrimitives.ReadUInt16LittleEndian(reader.Bytes(2));
            var match = Lz4Length(ref reader, token & 15, size) + 4;
            if (distance == 0 || distance > length || match > size - length) throw new InvalidDataException("the file is damaged");
            for (var i = 0; i < match; i++, length++) output[length] = output[length - distance]; //they may overlap
        }
        return length == size ? output : throw new EndOfStreamException("the file is cut off");
    }
    private static int Lz4Length(ref Reader reader, int length, int maximum)
    {
        if (length < 15) return length;
        byte more;
        do
        {
            more = reader.Bytes(1)[0];
            length += more;
            if (length > maximum) throw new InvalidDataException("the file is damaged");
        } while (more == 255);
        return length;
    }

    /// <summary>
    /// Searches in data that arrives in parts
    /// </summary>
    private class Search(Predicate<string> accept)
    {
        private static ReadOnlySpan<byte> Ending => ".shader"u8;
        private readonly List<byte> _text = [];
        public int Length { get; private set; }
        private int _paths;

        public string Add(ReadOnlySpan<byte> data)
        {
            Length += data.Length;
            foreach (var value in data)
            {
                if (value is < 0x20 or > 0x7E)
                {
                    _text.Clear();
                    continue;
                }
                if (_text.Count == MaxPathLength) _text.RemoveRange(0, MaxPathLength / 2);
                _text.Add(value);
                if (value != (byte)'r' || _text.Count <= Ending.Length) continue;
                var text = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_text);
                if (!text.EndsWith(Ending)) continue;
                if (++_paths > MaxPaths) throw new InvalidDataException("the file has far too many names");
                var path = Encoding.ASCII.GetString(text);
                if (accept(path)) return path;
            }
            return null;
        }
    }
}
