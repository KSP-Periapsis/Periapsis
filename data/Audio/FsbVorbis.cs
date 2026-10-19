// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Buffers.Binary;
using NVorbis;

namespace Periapsis.Data.Audio;

/// <summary>
/// Decodes the Vorbis banks inside FSB5 (plan 399, docs/08 section 2.2.9). A bank's sample holds only Vorbis audio packets, each behind a 16-bit size; the
/// identification and setup headers a standard decoder needs are not in it. The bank names its setup header by a CRC-32 (extra chunk type 11), and the
/// install's own player library carries a table of (address, size, CRC-32) triples for the setup headers it knows. <see cref="SetupHeaderTable"/> finds that
/// table in the player file at run time (by its shape, not a fixed offset), so no codebook bytes are kept in this repository. The packets are then wrapped
/// into an in-memory Ogg stream with the headers and read by NVorbis (MIT licence, a public Ogg/Vorbis decoder). Nothing is written to disk.
/// </summary>
public static class FsbVorbis
{
    /// <summary>Blocksize exponents (short, long) tried in order; the first whose decode matches the bank's frame count wins (docs/08 section 2.2.9).</summary>
    private static readonly (int Short, int Long)[] BlockSizeCandidates = { (8, 11), (9, 12), (8, 10), (7, 10), (7, 11), (6, 11), (9, 11), (10, 13) };

    /// <summary>The blocksize pair the last successful decode used (diagnostics for the census).</summary>
    public static (int Short, int Long) LastBlockSizes { get; private set; }

    /// <summary>Decodes a Vorbis bank's first sample. Returns null when the setup header's CRC is not in <paramref name="setups"/> or no blocksize pair fits.</summary>
    public static PcmAudio? Decode(Fsb5Bank bank, SetupHeaderTable setups)
    {
        Guard.ThrowIfNull(bank);
        Guard.ThrowIfNull(setups);
        if (bank.Mode != (int)Fsb5Codec.Vorbis || bank.VorbisSetupCrc is not { } crc || !setups.TryGet(crc, out var setup))
            return null;
        var packets = bank.ReadVorbisPackets();
        foreach (var (s, l) in BlockSizeCandidates)
        {
            var ogg = BuildOgg(bank.Channels, bank.SampleRate, s, l, setup, packets, bank.FrameCount);
            var audio = TryRead(ogg, bank.Channels, bank.FrameCount);
            if (audio is not null)
            {
                LastBlockSizes = (s, l);
                return audio;
            }
        }
        return null;
    }

    /// <summary>Decodes a standard Ogg Vorbis file (a loose <c>.ogg</c>).</summary>
    public static PcmAudio DecodeOgg(byte[] file)
    {
        Guard.ThrowIfNull(file);
        using var reader = new VorbisReader(new MemoryStream(file, false), true);
        return ReadAll(reader, -1)!;
    }

    private static PcmAudio? TryRead(byte[] ogg, int channels, long frames)
    {
        try
        {
            using var reader = new VorbisReader(new MemoryStream(ogg, false), true);
            if (reader.Channels != channels)
                return null;
            return ReadAll(reader, frames);
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or ArgumentException or IOException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Reads every sample; when <paramref name="expectedFrames"/> is not negative the decode must land within 2 % of it, else null.</summary>
    private static PcmAudio? ReadAll(VorbisReader reader, long expectedFrames)
    {
        var channels = reader.Channels;
        var data = new float[Math.Max(65536, (int)Math.Min(int.MaxValue / 2, Math.Max(0, expectedFrames) * channels + 8192))];
        var count = 0;
        var buffer = new float[4096 * channels];
        int n;
        while ((n = reader.ReadSamples(buffer, 0, buffer.Length)) > 0)
        {
            if (count + n > data.Length)
                Array.Resize(ref data, Math.Max(data.Length * 2, count + n));
            Array.Copy(buffer, 0, data, count, n);
            count += n;
        }
        var frames = count / channels;
        if (expectedFrames >= 0 && (frames < expectedFrames * 0.98 || frames > expectedFrames * 1.02 + 2048))
            return null;
        var samples = new float[frames * channels];
        Array.Copy(data, samples, samples.Length);
        if (expectedFrames >= 0 && frames > expectedFrames)
            Array.Resize(ref samples, (int)expectedFrames * channels);
        return new PcmAudio(channels, reader.SampleRate, samples);
    }

    /// <summary>An in-memory Ogg stream: identification, comment and setup headers, then one page per audio packet; the last page carries the frame count.</summary>
    internal static byte[] BuildOgg(int channels, int rate, int shortExp, int longExp, byte[] setup, IReadOnlyList<byte[]> packets, long frames)
    {
        var ms = new MemoryStream();
        var seq = 0;
        var ident = new byte[30];
        ident[0] = 1;
        "vorbis"u8.CopyTo(ident.AsSpan(1));
        BinaryPrimitives.WriteInt32LittleEndian(ident.AsSpan(7), 0);
        ident[11] = (byte)channels;
        BinaryPrimitives.WriteInt32LittleEndian(ident.AsSpan(12), rate);
        ident[28] = (byte)((longExp << 4) | shortExp);
        ident[29] = 1;
        WritePage(ms, 0x02, 0, seq++, new[] { ident });

        var comment = new List<byte> { 3 };
        comment.AddRange("vorbis"u8.ToArray());
        var vendor = "periapsis"u8.ToArray();
        comment.AddRange(BitConverter.GetBytes(vendor.Length));
        comment.AddRange(vendor);
        comment.AddRange(BitConverter.GetBytes(0));
        comment.Add(1);
        WritePage(ms, 0x00, 0, seq++, new[] { comment.ToArray(), setup });

        for (var i = 0; i < packets.Count; i++)
        {
            var last = i == packets.Count - 1;
            WritePage(ms, last ? (byte)0x04 : (byte)0x00, last ? frames : -1, seq++, new[] { packets[i] });
        }
        return ms.ToArray();
    }

    private static void WritePage(MemoryStream ms, byte flags, long granule, int sequence, byte[][] packets)
    {
        var segments = new List<byte>();
        foreach (var p in packets)
        {
            var left = p.Length;
            while (left >= 255)
            {
                segments.Add(255);
                left -= 255;
            }
            segments.Add((byte)left);
        }
        if (segments.Count > 255)
            throw new InvalidDataException("Ogg page needs more than 255 segments");
        var page = new List<byte>(27 + segments.Count + packets.Sum(p => p.Length));
        page.AddRange("OggS"u8.ToArray());
        page.Add(0);
        page.Add(flags);
        page.AddRange(BitConverter.GetBytes(granule));
        page.AddRange(BitConverter.GetBytes(1));
        page.AddRange(BitConverter.GetBytes(sequence));
        page.AddRange(new byte[4]);
        page.Add((byte)segments.Count);
        page.AddRange(segments);
        foreach (var p in packets)
            page.AddRange(p);
        var bytes = page.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(22), OggCrc(bytes));
        ms.Write(bytes, 0, bytes.Length);
    }

    private static readonly uint[] OggTable = BuildOggTable();

    private static uint[] BuildOggTable()
    {
        var t = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            var r = i << 24;
            for (var k = 0; k < 8; k++)
                r = (r & 0x80000000) != 0 ? (r << 1) ^ 0x04C11DB7 : r << 1;
            t[i] = r;
        }
        return t;
    }

    /// <summary>The Ogg page checksum: CRC-32 with polynomial 0x04C11DB7, not reflected, zero initial value.</summary>
    internal static uint OggCrc(byte[] data)
    {
        uint crc = 0;
        foreach (var b in data)
            crc = (crc << 8) ^ OggTable[((crc >> 24) & 0xFF) ^ b];
        return crc;
    }

    /// <summary>The standard (reflected, 0xEDB88320) CRC-32 the bank's setup identifier uses.</summary>
    internal static uint Crc32(byte[] data, int offset, int length)
    {
        var crc = 0xFFFFFFFFu;
        for (var i = 0; i < length; i++)
        {
            crc ^= data[offset + i];
            for (var k = 0; k < 8; k++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }
        return ~crc;
    }
}

/// <summary>
/// The setup headers the install's player library carries, by CRC-32 (docs/08 section 2.2.9). Found by shape in the PE file: a table of 32-byte entries
/// (image address of the header, its size, its CRC-32) whose address lands on a Vorbis setup-packet start (<c>05 "vorbis"</c>) and whose bytes hash to the
/// CRC. Reads the file once; the headers stay in memory only.
/// </summary>
public sealed class SetupHeaderTable
{
    private readonly Dictionary<uint, byte[]> _byCrc = new();

    public int Count => _byCrc.Count;

    public bool TryGet(uint crc, out byte[] setup) => _byCrc.TryGetValue(crc, out setup!);

    /// <summary>Scans a PE image (the install's <c>UnityPlayer.dll</c>) for the table. An empty table (no match) is a valid result the caller reports.</summary>
    public static SetupHeaderTable Scan(byte[] image)
    {
        Guard.ThrowIfNull(image);
        var table = new SetupHeaderTable();
        if (image.Length < 0x200 || image[0] != 'M' || image[1] != 'Z')
            return table;
        var pe = BinaryPrimitives.ReadInt32LittleEndian(image.AsSpan(0x3C, 4));
        if (pe < 0 || pe + 24 + 112 > image.Length || BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(pe, 4)) != 0x4550)
            return table;
        var sections = BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(pe + 6, 2));
        var optSize = BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(pe + 20, 2));
        var opt = pe + 24;
        if (BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(opt, 2)) != 0x20B)
            return table; // PE32+ only
        var imageBase = BinaryPrimitives.ReadUInt64LittleEndian(image.AsSpan(opt + 24, 8));
        var secTable = opt + optSize;
        var map = new List<(uint Va, uint Size, uint Raw)>();
        for (var s = 0; s < sections && secTable + (s + 1) * 40 <= image.Length; s++)
        {
            var o = secTable + s * 40;
            var vsize = BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(o + 8, 4));
            var va = BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(o + 12, 4));
            var rawSize = BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(o + 16, 4));
            var raw = BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(o + 20, 4));
            map.Add((va, Math.Min(vsize, rawSize), raw));
        }

        long ToFile(ulong ptr, uint size)
        {
            if (ptr < imageBase || ptr - imageBase > 0x7FFFFFFF)
                return -1;
            var rva = (uint)(ptr - imageBase);
            foreach (var (va, vs, raw) in map)
                if (rva >= va && (ulong)rva + size <= (ulong)va + vs)
                    return raw + (rva - va);
            return -1;
        }

        for (var i = 0; i + 32 <= image.Length; i += 8)
        {
            var ptrA = BinaryPrimitives.ReadUInt64LittleEndian(image.AsSpan(i, 8));
            if (ptrA < imageBase || ptrA - imageBase > 0x7FFFFFFF)
                continue;
            var size = BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(i + 8, 4));
            if (size < 200 || size > 20000)
                continue;
            var crc = BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(i + 12, 4));
            if (table._byCrc.ContainsKey(crc))
                continue;
            var fileA = ToFile(ptrA, 1);
            if (fileA < 0)
                continue;
            var ptrB = BinaryPrimitives.ReadUInt64LittleEndian(image.AsSpan(i + 16, 8));
            byte[]? setup = null;
            if (ptrB == 0)
            {
                // A whole setup header at A.
                var file = ToFile(ptrA, size);
                if (file >= 0 && image[file] == 5 && image[file + 1] == 'v' && image[file + 2] == 'o')
                    setup = image.AsSpan((int)file, (int)size).ToArray();
            }
            else
            {
                // A stripped one: the codebook part at B (sizeB bytes), then the bytes that follow it in the image up to the setup's size, the first k of them
                // replaced by the k bytes at A (docs/08 section 2.2.9).
                var sizeB = BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(i + 24, 4));
                var k = BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(i + 28, 4));
                var fileB = ToFile(ptrB, size);
                if (fileB >= 0 && sizeB < size && k <= size - sizeB && fileA + k <= image.Length && image[fileB] == 5 && image[fileB + 1] == 'v' && image[fileB + 2] == 'o')
                {
                    var built = image.AsSpan((int)fileB, (int)size).ToArray();
                    Array.Copy(image, fileA, built, (int)sizeB, (int)k);
                    setup = built;
                }
            }
            if (setup is not null && FsbVorbis.Crc32(setup, 0, setup.Length) == crc)
                table._byCrc[crc] = setup;
        }
        return table;
    }
}
