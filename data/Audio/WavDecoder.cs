// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Buffers.Binary;

namespace Periapsis.Data.Audio;

/// <summary>
/// Decodes a RIFF/WAVE file (docs/08 section 2.1; the loose GameData clips): integer PCM at 8, 16, 24 and 32 bits and 32/64-bit IEEE float (the install's own files
/// are 16-bit and 24-bit integer and 32-bit float, plan 315 census). Extensible headers read their sub-format's first two bytes as the tag.
/// </summary>
public static class WavDecoder
{
    private const ushort TagPcm = 1;
    private const ushort TagFloat = 3;
    private const ushort TagExtensible = 0xFFFE;

    /// <summary>Decodes <paramref name="bytes"/>; throws <see cref="InvalidDataException"/> on anything that is not a supported WAVE.</summary>
    public static PcmAudio Decode(byte[] bytes)
    {
        Guard.ThrowIfNull(bytes);
        if (bytes.Length < 12 || bytes[0] != 'R' || bytes[1] != 'I' || bytes[2] != 'F' || bytes[3] != 'F' || bytes[8] != 'W' || bytes[9] != 'A' || bytes[10] != 'V' || bytes[11] != 'E')
            throw new InvalidDataException("not a RIFF/WAVE file");

        var pos = 12;
        ushort tag = 0, channels = 0, bits = 0;
        uint rate = 0;
        var haveFmt = false;
        while (pos + 8 <= bytes.Length)
        {
            var id = (bytes[pos], bytes[pos + 1], bytes[pos + 2], bytes[pos + 3]);
            var size = (long)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(pos + 4, 4));
            var body = pos + 8;
            if (id == ((byte)'f', (byte)'m', (byte)'t', (byte)' '))
            {
                if (size < 16 || body + 16 > bytes.Length)
                    throw new InvalidDataException("fmt chunk too short");
                tag = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(body, 2));
                channels = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(body + 2, 2));
                rate = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(body + 4, 4));
                bits = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(body + 14, 2));
                if (tag == TagExtensible && size >= 26 && body + 26 <= bytes.Length)
                    tag = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(body + 24, 2));
                haveFmt = true;
            }
            else if (id == ((byte)'d', (byte)'a', (byte)'t', (byte)'a'))
            {
                if (!haveFmt)
                    throw new InvalidDataException("data chunk before fmt chunk");
                var available = Math.Min(size, bytes.Length - body);
                return Convert(bytes, body, (int)available, tag, channels, (int)rate, bits);
            }
            pos = (int)Math.Min(int.MaxValue, body + size + (size & 1));
        }
        throw new InvalidDataException("no data chunk");
    }

    private static PcmAudio Convert(byte[] b, int start, int length, ushort tag, int channels, int rate, int bits)
    {
        if (channels < 1 || rate < 1)
            throw new InvalidDataException("bad channel count or rate");
        var bytesPerSample = bits / 8;
        if (bytesPerSample < 1 || bits % 8 != 0)
            throw new InvalidDataException($"unsupported depth {bits}");
        var count = length / bytesPerSample / channels * channels;
        var s = new float[count];
        var p = start;
        for (var i = 0; i < count; i++, p += bytesPerSample)
        {
            if (tag == TagPcm)
            {
                s[i] = bits switch
                {
                    8 => (b[p] - 128) / 128f,
                    16 => (short)(b[p] | (b[p + 1] << 8)) / 32768f,
                    24 => (((b[p] << 8) | (b[p + 1] << 16) | (b[p + 2] << 24)) >> 8) / 8388608f,
                    32 => (b[p] | (b[p + 1] << 8) | (b[p + 2] << 16) | (b[p + 3] << 24)) / 2147483648f,
                    _ => throw new InvalidDataException($"unsupported PCM depth {bits}"),
                };
            }
            else if (tag == TagFloat && bits == 32)
                s[i] = BitConverter.ToSingle(b, p);
            else if (tag == TagFloat && bits == 64)
                s[i] = (float)BitConverter.ToDouble(b, p);
            else
                throw new InvalidDataException($"unsupported WAVE format tag {tag} at {bits} bits");
        }
        return new PcmAudio(channels, rate, s);
    }
}
