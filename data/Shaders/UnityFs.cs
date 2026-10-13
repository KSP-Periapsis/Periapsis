// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;

namespace Periapsis.Data.Shaders;

/// <summary>One file inside a UnityFS container.</summary>
public sealed class UnityFsNode
{
    public UnityFsNode(string path, uint flags, byte[] data)
    {
        Path = path;
        Flags = flags;
        Data = data;
    }

    public string Path { get; }
    public uint Flags { get; }
    public byte[] Data { get; }
}

/// <summary>A fully read UnityFS container: header strings and every node's bytes.</summary>
public sealed class UnityFsBundle
{
    public uint FormatVersion { get; internal set; }
    public string MinPlayerVersion { get; internal set; } = "";
    public string UnityVersion { get; internal set; } = "";
    public List<UnityFsNode> Nodes { get; } = new List<UnityFsNode>();
    /// <summary>Compression code of each data block (<c>flags &amp; 0x3F</c>): 0 none, 1 LZMA, 2/3 LZ4.</summary>
    public List<uint> BlockCompression { get; } = new List<uint>();
}

/// <summary>
/// UnityFS container reader (header, blocks-info, every data block decompressed, nodes sliced out) and a minimal
/// writer (format 6, one uncompressed block, one node). docs/08 §1.3 and docs/27 §3.1, §5 step 7. Plan 216.
/// </summary>
public static class UnityFs
{
    private const string Signature = "UnityFS";

    /// <summary>True when the file starts with the UnityFS signature.</summary>
    public static bool IsUnityFs(string path)
    {
        try
        {
            using var f = File.OpenRead(path);
            var h = new byte[8];
            return f.Read(h, 0, 8) == 8 && Encoding.ASCII.GetString(h, 0, 7) == Signature && h[7] == 0;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The producing engine version from the header alone, or null when the file is not UnityFS.</summary>
    public static string? ReadHeaderUnityVersion(string path)
    {
        var head = new byte[256];
        int got;
        using (var f = File.OpenRead(path))
            got = f.Read(head, 0, head.Length);
        var p = 0;
        string? Next()
        {
            var s = p;
            while (p < got && head[p] != 0) p++;
            if (p >= got) return null;
            var r = Encoding.UTF8.GetString(head, s, p - s);
            p++;
            return r;
        }
        if (Next() != Signature) return null;
        p += 4; // format version
        if (Next() == null) return null;
        return Next();
    }

    public static UnityFsBundle Read(string path) => Read(File.ReadAllBytes(path));

    public static UnityFsBundle Read(byte[] b)
    {
        var r = new BigEndianReader(b);
        if (r.CString() != Signature) throw new InvalidDataException("not a UnityFS container");
        var fb = new UnityFsBundle { FormatVersion = r.U32(), MinPlayerVersion = r.CString(), UnityVersion = r.CString() };
        var total = r.I64();
        if (total != b.Length) throw new InvalidDataException($"declared size {total} != file size {b.Length}");
        uint cInfo = r.U32(), uInfo = r.U32(), flags = r.U32();
        if (fb.FormatVersion >= 7) r.Position = (r.Position + 15) & ~15;
        var infoAtEnd = (flags & 0x80) != 0;
        var infoOff = infoAtEnd ? b.Length - (int)cInfo : r.Position;
        byte[] info;
        switch (flags & 0x3F)
        {
            case 0: info = Slice(b, infoOff, (int)uInfo); break;
            case 2:
            case 3: info = Lz4Block.Decode(b, infoOff, (int)cInfo, (int)uInfo); break;
            default: throw new InvalidDataException($"blocks-info compression {flags & 0x3F}");
        }
        var dataOff = infoAtEnd ? r.Position : infoOff + (int)cInfo;

        var q = new BigEndianReader(info) { Position = 16 };
        var nBlocks = (int)q.U32();
        var blocks = new List<(uint U, uint C, ushort F)>(nBlocks);
        for (var i = 0; i < nBlocks; i++) blocks.Add((q.U32(), q.U32(), q.U16()));
        var nNodes = (int)q.U32();
        var nodes = new List<(long Off, long Size, uint Flags, string Path)>(nNodes);
        for (var i = 0; i < nNodes; i++) nodes.Add((q.I64(), q.I64(), q.U32(), q.CString()));

        long totalU = 0;
        foreach (var bl in blocks) totalU += bl.U;
        var data = new byte[totalU];
        long o = 0;
        var p = dataOff;
        foreach (var bl in blocks)
        {
            var comp = bl.F & 0x3Fu;
            fb.BlockCompression.Add(comp);
            byte[] chunk;
            switch (comp)
            {
                case 0: chunk = Slice(b, p, (int)bl.C); break;
                case 1: chunk = LzmaDecoder.Decode(b, p, (int)bl.C, (int)bl.U); break;
                case 2:
                case 3: chunk = Lz4Block.Decode(b, p, (int)bl.C, (int)bl.U); break;
                default: throw new InvalidDataException($"block compression {comp}");
            }
            Buffer.BlockCopy(chunk, 0, data, (int)o, chunk.Length);
            o += bl.U;
            p += (int)bl.C;
        }
        foreach (var n in nodes)
        {
            if (n.Off < 0 || n.Size < 0 || n.Off + n.Size > data.Length)
                throw new InvalidDataException($"node {n.Path} outside the data stream");
            fb.Nodes.Add(new UnityFsNode(n.Path, n.Flags, Slice(data, (int)n.Off, (int)n.Size)));
        }
        return fb;
    }

    /// <summary>
    /// Raw blocks of a container without decompressing them, for tests that cross-check a decoder:
    /// (offset in file, compressed size, uncompressed size, compression code).
    /// </summary>
    public static List<(int Offset, int Compressed, int Uncompressed, uint Compression)> RawBlocks(byte[] b)
    {
        var r = new BigEndianReader(b);
        if (r.CString() != Signature) throw new InvalidDataException("not a UnityFS container");
        var version = r.U32();
        r.CString();
        r.CString();
        r.I64();
        uint cInfo = r.U32(), uInfo = r.U32(), flags = r.U32();
        if (version >= 7) r.Position = (r.Position + 15) & ~15;
        var infoAtEnd = (flags & 0x80) != 0;
        var infoOff = infoAtEnd ? b.Length - (int)cInfo : r.Position;
        var info = (flags & 0x3F) == 0 ? Slice(b, infoOff, (int)uInfo) : Lz4Block.Decode(b, infoOff, (int)cInfo, (int)uInfo);
        var p = infoAtEnd ? r.Position : infoOff + (int)cInfo;
        var q = new BigEndianReader(info) { Position = 16 };
        var n = (int)q.U32();
        var result = new List<(int, int, int, uint)>(n);
        for (var i = 0; i < n; i++)
        {
            uint u = q.U32(), c = q.U32();
            var f = q.U16();
            result.Add((p, (int)c, (int)u, f & 0x3Fu));
            p += (int)c;
        }
        return result;
    }

    /// <summary>Format-6 container: one uncompressed block, blocks-info inline after the header, one node.</summary>
    public static byte[] Write(string unityVersion, string nodePath, byte[] payload, uint nodeFlags = 4)
    {
        var info = new MemoryStream();
        info.Write(new byte[16], 0, 16); // uncompressed-data hash, unused
        W32(info, 1);
        W32(info, (uint)payload.Length);
        W32(info, (uint)payload.Length);
        W16(info, 0);
        W32(info, 1);
        W64(info, 0);
        W64(info, payload.Length);
        W32(info, nodeFlags);
        WStr(info, nodePath);
        var infoBytes = info.ToArray();

        var head = new MemoryStream();
        WStr(head, Signature);
        W32(head, 6);
        WStr(head, "5.x.x");
        WStr(head, unityVersion);
        var total = head.Length + 8 + 12 + infoBytes.Length + payload.Length;
        W64(head, total);
        W32(head, (uint)infoBytes.Length);
        W32(head, (uint)infoBytes.Length);
        W32(head, 0x40); // blocks and directory info combined, uncompressed
        head.Write(infoBytes, 0, infoBytes.Length);
        head.Write(payload, 0, payload.Length);
        if (head.Length != total) throw new InvalidOperationException("UnityFS size arithmetic");
        return head.ToArray();
    }

    private static byte[] Slice(byte[] b, int off, int len)
    {
        if (off < 0 || len < 0 || off + len > b.Length) throw new InvalidDataException("range outside the file");
        var r = new byte[len];
        Buffer.BlockCopy(b, off, r, 0, len);
        return r;
    }

    private static void W32(Stream s, uint v)
    {
        s.WriteByte((byte)(v >> 24)); s.WriteByte((byte)(v >> 16)); s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v);
    }

    private static void W16(Stream s, ushort v)
    {
        s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v);
    }

    private static void W64(Stream s, long v)
    {
        for (var i = 7; i >= 0; i--) s.WriteByte((byte)(v >> (8 * i)));
    }

    private static void WStr(Stream s, string v)
    {
        var x = Encoding.UTF8.GetBytes(v);
        s.Write(x, 0, x.Length);
        s.WriteByte(0);
    }

    private sealed class BigEndianReader
    {
        private readonly byte[] _b;
        public int Position;

        public BigEndianReader(byte[] b) => _b = b;

        public uint U32()
        {
            var v = (uint)(_b[Position] << 24 | _b[Position + 1] << 16 | _b[Position + 2] << 8 | _b[Position + 3]);
            Position += 4;
            return v;
        }

        public ushort U16()
        {
            var v = (ushort)(_b[Position] << 8 | _b[Position + 1]);
            Position += 2;
            return v;
        }

        public long I64()
        {
            long v = 0;
            for (var i = 0; i < 8; i++) v = (v << 8) | _b[Position + i];
            Position += 8;
            return v;
        }

        public string CString()
        {
            var s = Position;
            while (_b[Position] != 0) Position++;
            var r = Encoding.UTF8.GetString(_b, s, Position - s);
            Position++;
            return r;
        }
    }
}

/// <summary>Raw LZ4 block decoder (no frame), as used by UnityFS blocks-info and LZ4/LZ4HC data blocks.</summary>
public static class Lz4Block
{
    public static byte[] Decode(byte[] src, int srcOff, int srcLen, int dstLen)
    {
        var dst = new byte[dstLen];
        int i = srcOff, end = srcOff + srcLen, o = 0;
        while (i < end)
        {
            int token = src[i++];
            var lit = token >> 4;
            if (lit == 15)
            {
                int b;
                do { b = src[i++]; lit += b; } while (b == 255);
            }
            if (lit > 0)
            {
                if (o + lit > dstLen || i + lit > end) throw new InvalidDataException("LZ4 literal run out of range");
                Buffer.BlockCopy(src, i, dst, o, lit);
                i += lit;
                o += lit;
            }
            if (i >= end) break;
            var offset = src[i] | (src[i + 1] << 8);
            i += 2;
            var match = token & 0xF;
            if (match == 15)
            {
                int b;
                do { b = src[i++]; match += b; } while (b == 255);
            }
            match += 4;
            var from = o - offset;
            if (offset == 0 || from < 0 || o + match > dstLen) throw new InvalidDataException("LZ4 match out of range");
            for (var k = 0; k < match; k++) dst[o + k] = dst[from + k];
            o += match;
        }
        if (o != dstLen) throw new InvalidDataException($"LZ4 produced {o} bytes, expected {dstLen}");
        return dst;
    }
}
