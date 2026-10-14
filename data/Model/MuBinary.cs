// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;

namespace Periapsis.Data.Model;

/// <summary>
/// Primitive encodings for the model container (docs/02 §2).
/// Strings use the .NET BinaryWriter 7-bit length-prefixed form.
/// </summary>
public sealed class MuBinaryReader
{
    private readonly byte[] _data;
    private int _pos;

    public MuBinaryReader(byte[] data)
    {
        _data = data ?? throw new ArgumentNullException(nameof(data));
        _pos = 0;
    }

    public int Position
    {
        get => _pos;
        set
        {
            if (value < 0 || value > _data.Length)
                throw new ArgumentOutOfRangeException(nameof(value));
            _pos = value;
        }
    }

    public int Length => _data.Length;
    public int Remaining => _data.Length - _pos;
    public bool Eof => _pos >= _data.Length;

    public byte[] Data => _data;

    public uint ReadUInt32()
    {
        Ensure(4);
        var v = BitConverter.ToUInt32(_data, _pos);
        _pos += 4;
        return v;
    }

    public int ReadInt32() => unchecked((int)ReadUInt32());

    public float ReadSingle()
    {
        Ensure(4);
        var v = BitConverter.ToSingle(_data, _pos);
        _pos += 4;
        return v;
    }

    public byte ReadByte()
    {
        Ensure(1);
        return _data[_pos++];
    }

    public void Skip(int count)
    {
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        Ensure(count);
        _pos += count;
    }

    /// <summary>
    /// 7-bit length-prefixed ASCII string (docs/02 §2). Empty strings are valid.
    /// </summary>
    public string ReadString()
    {
        var len = Read7BitEncodedInt();
        if (len < 0)
            throw new InvalidDataException($"Negative string length at 0x{_pos:X}");
        Ensure(len);
        // Corpus is ASCII; decode as Latin-1-safe single-byte to avoid throw on any byte.
        var s = Encoding.ASCII.GetString(_data, _pos, len);
        _pos += len;
        return s;
    }

    public int Read7BitEncodedInt()
    {
        // Same algorithm as BinaryReader.Read7BitEncodedInt.
        uint result = 0;
        var shift = 0;
        byte b;
        do
        {
            if (shift == 35)
                throw new InvalidDataException($"Invalid 7-bit encoded integer at 0x{_pos:X}");
            Ensure(1);
            b = _data[_pos++];
            result |= (uint)(b & 0x7F) << shift;
            shift += 7;
        } while ((b & 0x80) != 0);

        return (int)result;
    }

    public bool TryPeekUInt32(out uint value)
    {
        if (Remaining < 4)
        {
            value = 0;
            return false;
        }

        value = BitConverter.ToUInt32(_data, _pos);
        return true;
    }

    public uint PeekUInt32()
    {
        if (Remaining < 4)
            throw new EndOfStreamException();
        return BitConverter.ToUInt32(_data, _pos);
    }

    private void Ensure(int n)
    {
        if (Remaining < n)
            throw new EndOfStreamException($"Need {n} bytes at 0x{_pos:X}, have {Remaining}");
    }
}
