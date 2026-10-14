// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>Little-endian binary reader for SerializedFile metadata and object data (docs/14 §2).</summary>
internal ref struct LittleEndianReader
{
    private readonly byte[] _data;
    public int Position;

    public LittleEndianReader(byte[] data, int position)
    {
        _data = data;
        Position = position;
    }

    public bool CanRead(int count) => Position + count <= _data.Length;

    public byte ReadByte() => _data[Position++];

    public short ReadInt16()
    {
        var v = BitConverter.ToInt16(_data, Position);
        Position += 2;
        return v;
    }

    public int ReadInt32()
    {
        var v = BitConverter.ToInt32(_data, Position);
        Position += 4;
        return v;
    }

    public uint ReadUInt32()
    {
        var v = BitConverter.ToUInt32(_data, Position);
        Position += 4;
        return v;
    }

    public long ReadInt64()
    {
        var v = BitConverter.ToInt64(_data, Position);
        Position += 8;
        return v;
    }

    public float ReadFloat()
    {
        var v = BitConverter.ToSingle(_data, Position);
        Position += 4;
        return v;
    }

    public byte[] ReadBytes(int count)
    {
        var buf = new byte[count];
        Array.Copy(_data, Position, buf, 0, count);
        Position += count;
        return buf;
    }

    /// <summary>Read an aligned string (docs/14 §2): int32 length, ASCII payload, pad to 4-byte alignment.</summary>
    public string ReadAlignedString(int limit)
    {
        int len = ReadInt32();
        if (len < 0 || len > 1024 || Position + len > limit)
            throw new InvalidDataException($"string length {len} out of range at position {Position}");
        var s = System.Text.Encoding.ASCII.GetString(_data, Position, len);
        Position += len;
        Align4();
        return s;
    }

    /// <summary>
    /// Read a NUL-terminated C string (docs/14 §7.17.1). The metadata tail uses C strings, not the
    /// int32-length-prefixed aligned strings that object payloads use — using <see cref="ReadAlignedString"/>
    /// here would silently derail every subsequent field.
    /// </summary>
    public string ReadCString()
    {
        int start = Position;
        while (Position < _data.Length && _data[Position] != 0)
            Position++;
        var s = System.Text.Encoding.ASCII.GetString(_data, start, Position - start);
        if (Position < _data.Length)
            Position++; // skip NUL
        return s;
    }

    public void Align4()
    {
        int rem = Position % 4;
        if (rem != 0) Position += 4 - rem;
    }
}

/// <summary>Big-endian binary reader for the SerializedFile header's first four fields (docs/14 §3).</summary>
internal ref struct BigEndianReader
{
    private readonly byte[] _data;
    public int Position;

    public BigEndianReader(byte[] data, int position)
    {
        _data = data;
        Position = position;
    }

    public uint ReadUInt32()
    {
        uint v = (uint)(_data[Position] << 24 | _data[Position + 1] << 16 |
                         _data[Position + 2] << 8 | _data[Position + 3]);
        Position += 4;
        return v;
    }
}
