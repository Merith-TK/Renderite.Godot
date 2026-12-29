using System;
using System.IO;

namespace Renderite.Godot.Source.Helpers;

/// <summary>
/// Unpacks raw LZMA data (without the header of .lzma files), .NET can't. Made for small files that may be damaged: it only
/// allocates what it has really unpacked, and always ends, because every step either writes a byte or uses up input
/// </summary>
public class LzmaDecoder
{
    private const int ProbabilityBits = 11;
    private const int Half = 1 << ProbabilityBits - 1;
    private const int MatchMinLength = 2;

    private readonly byte[] _input;
    private readonly int _inputEnd;
    private int _inputPosition;
    private uint _range = 0xFFFFFFFF, _code;

    private readonly int _literalContextBits, _literalPositionMask, _positionMask;
    private readonly long _dictionarySize;

    private byte[] _output;
    /// <summary>
    /// What was unpacked until now
    /// </summary>
    public ReadOnlySpan<byte> Output => _output.AsSpan(0, _length);
    private int _length;
    private readonly int _size;
    public bool Finished => _length >= _size;

    private int _state;
    private int _distance0, _distance1, _distance2, _distance3;
    private int _copyLeft;

    private readonly ushort[] _literals;
    private readonly ushort[] _isMatch = Probabilities(12 << 4), _isRep0Long = Probabilities(12 << 4);
    private readonly ushort[] _isRep = Probabilities(12), _isRepG0 = Probabilities(12), _isRepG1 = Probabilities(12), _isRepG2 = Probabilities(12);
    private readonly ushort[] _slots = Probabilities(4 << 6), _specialDistances = Probabilities(1 + 128 - 14), _align = Probabilities(1 << 4);
    private readonly LengthDecoder _matchLength = new(), _repLength = new();

    private class LengthDecoder
    {
        public readonly ushort[] Choice = Probabilities(2), Low = Probabilities(16 << 3), Middle = Probabilities(16 << 3), High = Probabilities(1 << 8);
    }

    private static ushort[] Probabilities(int count)
    {
        var result = new ushort[count];
        Array.Fill(result, (ushort)Half);
        return result;
    }

    /// <param name="properties">the 5 bytes that describe the data: contexts and dictionary size</param>
    /// <param name="input">array with the packed data</param>
    /// <param name="start">where the data starts</param>
    /// <param name="end">where it ends</param>
    /// <param name="size">size when unpacked</param>
    public LzmaDecoder(ReadOnlySpan<byte> properties, byte[] input, int start, int end, int size)
    {
        int contexts = properties[0];
        if (contexts >= 9 * 5 * 5) throw new InvalidDataException("not LZMA");
        _literalContextBits = contexts % 9;
        var literalPositionBits = contexts / 9 % 5;
        //more is allowed, but needs megabytes for the probabilities, and nobody uses it
        if (_literalContextBits + literalPositionBits > 4) throw new InvalidDataException("unusual LZMA settings");
        _literalPositionMask = (1 << literalPositionBits) - 1;
        _positionMask = (1 << contexts / 45) - 1;
        _dictionarySize = Math.Max(BitConverter.ToUInt32(properties[1..]), 1 << 12);
        _literals = Probabilities(0x300 << _literalContextBits + literalPositionBits);

        _input = input;
        _inputPosition = start;
        _inputEnd = end;
        _size = size;
        _output = new byte[Math.Min(size, 1 << 16)];
        if (NextByte() != 0) throw new InvalidDataException("not LZMA");
        for (var i = 0; i < 4; i++) _code = _code << 8 | NextByte();
    }

    private byte NextByte() => _inputPosition < _inputEnd ? _input[_inputPosition++] : throw new EndOfStreamException("the file is cut off");

    private uint Bit(ref ushort probability)
    {
        var bound = (_range >> ProbabilityBits) * probability;
        uint bit;
        if (_code < bound)
        {
            _range = bound;
            probability += (ushort)((1 << ProbabilityBits) - probability >> 5);
            bit = 0;
        }
        else
        {
            _range -= bound;
            _code -= bound;
            probability -= (ushort)(probability >> 5);
            bit = 1;
        }
        Normalize();
        return bit;
    }

    private void Normalize()
    {
        if (_range >= 1 << 24) return;
        _range <<= 8;
        _code = _code << 8 | NextByte();
    }

    private uint DirectBits(int count)
    {
        uint result = 0;
        for (; count > 0; count--)
        {
            _range >>= 1;
            result <<= 1;
            if (_code >= _range)
            {
                _code -= _range;
                result |= 1;
            }
            Normalize();
        }
        return result;
    }

    private int Tree(Span<ushort> probabilities, int bits)
    {
        var node = 1;
        for (var i = 0; i < bits; i++) node = node << 1 | (int)Bit(ref probabilities[node]);
        return node - (1 << bits);
    }

    private int ReverseTree(Span<ushort> probabilities, int bits)
    {
        int node = 1, result = 0;
        for (var i = 0; i < bits; i++)
        {
            var bit = (int)Bit(ref probabilities[node]);
            node = node << 1 | bit;
            result |= bit << i;
        }
        return result;
    }

    private int Length(LengthDecoder decoder, int positionState)
    {
        if (Bit(ref decoder.Choice[0]) == 0) return Tree(decoder.Low.AsSpan(positionState << 3, 8), 3);
        if (Bit(ref decoder.Choice[1]) == 0) return 8 + Tree(decoder.Middle.AsSpan(positionState << 3, 8), 3);
        return 16 + Tree(decoder.High, 8);
    }

    private int Distance(int length)
    {
        var slot = Tree(_slots.AsSpan(Math.Min(length, 3) << 6, 64), 6);
        if (slot < 4) return slot;
        var directBits = (slot >> 1) - 1;
        var distance = (uint)(2 | slot & 1) << directBits;
        if (slot < 14) distance += (uint)ReverseTree(_specialDistances.AsSpan((int)distance - slot), directBits);
        else
        {
            distance += DirectBits(directBits - 4) << 4;
            distance += (uint)ReverseTree(_align, 4);
        }
        //larger ones don't fit into what we allow, that includes the end marker
        return distance < int.MaxValue ? (int)distance : throw new InvalidDataException("the file is damaged");
    }

    private void Write(byte value)
    {
        if (_length == _output.Length) Array.Resize(ref _output, (int)Math.Min(_size, _output.Length * 2L));
        _output[_length++] = value;
    }

    private void Literal()
    {
        var previous = _length > 0 ? _output[_length - 1] : 0;
        var context = ((_length & _literalPositionMask) << _literalContextBits) + (previous >> 8 - _literalContextBits);
        var probabilities = _literals.AsSpan(0x300 * context, 0x300);
        var symbol = 1;
        if (_state >= 7)
        {
            int match = _output[_length - _distance0 - 1];
            do
            {
                var matchBit = match >> 7 & 1;
                match <<= 1;
                var bit = (int)Bit(ref probabilities[(1 + matchBit << 8) + symbol]);
                symbol = symbol << 1 | bit;
                if (matchBit != bit) break;
            } while (symbol < 0x100);
        }
        while (symbol < 0x100) symbol = symbol << 1 | (int)Bit(ref probabilities[symbol]);
        Write((byte)symbol);
        _state = _state < 4 ? 0 : _state < 10 ? _state - 3 : _state - 6;
    }

    /// <summary>
    /// Unpacks until Output has at least this many bytes, or everything
    /// </summary>
    public void DecodeUntil(int length)
    {
        length = Math.Min(length, _size);
        while (_length < length)
        {
            if (_copyLeft > 0)
            {
                Write(_output[_length - _distance0 - 1]);
                _copyLeft--;
                continue;
            }

            var positionState = _length & _positionMask;
            if (Bit(ref _isMatch[(_state << 4) + positionState]) == 0)
            {
                Literal();
                continue;
            }

            int matchLength;
            if (Bit(ref _isRep[_state]) == 0)
            {
                _distance3 = _distance2;
                _distance2 = _distance1;
                _distance1 = _distance0;
                matchLength = Length(_matchLength, positionState);
                _state = _state < 7 ? 7 : 10;
                _distance0 = Distance(matchLength);
            }
            else
            {
                if (Bit(ref _isRepG0[_state]) == 0)
                {
                    if (Bit(ref _isRep0Long[(_state << 4) + positionState]) == 0)
                    {
                        CheckDistance();
                        _state = _state < 7 ? 9 : 11;
                        Write(_output[_length - _distance0 - 1]);
                        continue;
                    }
                }
                else
                {
                    int distance;
                    if (Bit(ref _isRepG1[_state]) == 0) distance = _distance1;
                    else
                    {
                        if (Bit(ref _isRepG2[_state]) == 0) distance = _distance2;
                        else
                        {
                            distance = _distance3;
                            _distance3 = _distance2;
                        }
                        _distance2 = _distance1;
                    }
                    _distance1 = _distance0;
                    _distance0 = distance;
                }
                matchLength = Length(_repLength, positionState);
                _state = _state < 7 ? 8 : 11;
            }
            CheckDistance();
            _copyLeft = matchLength + MatchMinLength;
        }
    }

    private void CheckDistance()
    {
        if (_distance0 >= _length || _distance0 >= _dictionarySize) throw new InvalidDataException("the file is damaged");
    }
}
