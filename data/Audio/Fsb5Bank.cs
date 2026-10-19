// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Buffers.Binary;

namespace Periapsis.Data.Audio;

/// <summary>The codec of an FSB5 bank's sample (the bank header's mode field, docs/08 section 2.2.4).</summary>
public enum Fsb5Codec
{
    /// <summary>Mode 2: plain 16-bit little-endian PCM. Decodable.</summary>
    Pcm16 = 2,
    /// <summary>Mode 15: Vorbis with the setup headers stripped (docs/08 section 2.2.7). Not decodable here.</summary>
    Vorbis = 15,
}

/// <summary>
/// One FSB5 bank, the container the install's embedded clips live in (docs/08 section 2.2: one single-sample bank per clip inside a <c>.resource</c> blob).
/// Reads the header and the first sample's header; decodes PCM16 payloads. Vorbis payloads are reported, not decoded (docs/08 section 2.2.7: the setup
/// headers are not in the bank, so a standard Vorbis decoder cannot open them).
/// </summary>
public sealed class Fsb5Bank
{
    private const int HeaderSizeV1 = 0x3C;
    private const int HeaderSizeV0 = 0x40;
    private static readonly int[] FrequencyTable = { 0, 8000, 11000, 11025, 16000, 22050, 24000, 32000, 44100, 48000, 96000 };

    private byte[] _bytes = Array.Empty<byte>();
    private int _payloadStart;
    private int _payloadSize;
    private long _firstOffset;

    private Fsb5Bank() { }

    /// <summary>The codec mode value of the bank (2 or 15 in the install; others are kept as read).</summary>
    public int Mode { get; private set; }

    /// <summary>The codec when it is one of the two the install uses; otherwise null.</summary>
    public Fsb5Codec? Codec => Mode == (int)Fsb5Codec.Pcm16 ? Fsb5Codec.Pcm16 : Mode == (int)Fsb5Codec.Vorbis ? Fsb5Codec.Vorbis : null;

    /// <summary>The Vorbis setup identifier (extra chunk type 11's first four bytes), when the bank has one (docs/08 section 2.2.9).</summary>
    public uint? VorbisSetupCrc { get; private set; }

    public int Channels { get; private set; }
    public int SampleRate { get; private set; }

    /// <summary>Frames in the first sample.</summary>
    public long FrameCount { get; private set; }

    /// <summary>Samples in the bank (1 on every bank of the install).</summary>
    public int SampleCount { get; private set; }

    /// <summary>Parses a bank from <paramref name="bytes"/> (exactly the bank's extent or more). Throws <see cref="InvalidDataException"/> on a malformed bank.</summary>
    public static Fsb5Bank Parse(byte[] bytes)
    {
        Guard.ThrowIfNull(bytes);
        if (bytes.Length < HeaderSizeV1 + 8 || bytes[0] != 'F' || bytes[1] != 'S' || bytes[2] != 'B' || bytes[3] != '5')
            throw new InvalidDataException("not an FSB5 bank");
        var version = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4, 4));
        var samples = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8, 4));
        var headersSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12, 4));
        var nameSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(16, 4));
        var dataSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(20, 4));
        var mode = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(24, 4));
        var headerBase = version == 0 ? HeaderSizeV0 : HeaderSizeV1;
        if (samples < 1 || headersSize < 8 || (long)headerBase + headersSize + nameSize + dataSize > bytes.Length)
            throw new InvalidDataException("FSB5 header sizes do not fit the bank");

        var bank = new Fsb5Bank { _bytes = bytes, Mode = mode, SampleCount = samples };
        var pos = headerBase;
        var bits = BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(pos, 8));
        pos += 8;
        var hasChunks = (bits & 1) != 0;
        var freqIndex = (int)((bits >> 1) & 0xF);
        bank.Channels = (int)((bits >> 5) & 0x3) + 1;
        bank._firstOffset = (long)((bits >> 7) & 0x7FFFFFF) * 32;
        bank.FrameCount = (long)(bits >> 34);
        var rate = freqIndex < FrequencyTable.Length ? FrequencyTable[freqIndex] : 0;
        var end = headerBase + headersSize;
        while (hasChunks && pos + 4 <= end)
        {
            var chunk = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(pos, 4));
            pos += 4;
            hasChunks = (chunk & 1) != 0;
            var size = (int)((chunk >> 1) & 0xFFFFFF);
            var type = (int)(chunk >> 25);
            if (type == 2 && size >= 4 && pos + 4 <= end)
                rate = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(pos, 4));
            else if (type == 11 && size >= 4 && pos + 4 <= end)
                bank.VorbisSetupCrc = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(pos, 4));
            pos += size;
        }
        if (rate < 1)
            throw new InvalidDataException("FSB5 sample rate unresolved");
        bank.SampleRate = rate;
        bank._payloadStart = headerBase + headersSize + nameSize;
        bank._payloadSize = dataSize;
        return bank;
    }

    /// <summary>
    /// Decodes the first sample when it is PCM16. Returns false for Vorbis and for any codec this build does not decode (the caller reports it).
    /// </summary>
    public bool TryDecodePcm16(out PcmAudio? audio)
    {
        audio = null;
        if (Mode != (int)Fsb5Codec.Pcm16)
            return false;
        var bytesNeeded = FrameCount * Channels * 2;
        if (_firstOffset + bytesNeeded > _payloadSize)
            throw new InvalidDataException("FSB5 PCM16 payload shorter than its frame count");
        var count = (int)(FrameCount * Channels);
        var s = new float[count];
        var p = _payloadStart + (int)_firstOffset;
        for (var i = 0; i < count; i++, p += 2)
            s[i] = (short)(_bytes[p] | (_bytes[p + 1] << 8)) / 32768f;
        audio = new PcmAudio(Channels, SampleRate, s);
        return true;
    }

    /// <summary>
    /// The Vorbis audio packets of the first sample: each is a 16-bit little-endian size and then that many bytes; a zero size or the payload's end stops it.
    /// Empty for a bank that is not Vorbis.
    /// </summary>
    public IReadOnlyList<byte[]> ReadVorbisPackets()
    {
        var list = new List<byte[]>();
        if (Mode != (int)Fsb5Codec.Vorbis)
            return list;
        var p = _payloadStart + (int)_firstOffset;
        var end = _payloadStart + _payloadSize;
        while (p + 2 <= end)
        {
            var len = _bytes[p] | (_bytes[p + 1] << 8);
            p += 2;
            if (len == 0 || p + len > end)
                break;
            var pk = new byte[len];
            Array.Copy(_bytes, p, pk, 0, len);
            list.Add(pk);
            p += len;
        }
        return list;
    }
}
