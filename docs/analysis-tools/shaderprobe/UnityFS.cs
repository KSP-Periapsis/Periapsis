// UnityFS container: full read (every block decompressed, every node sliced out) and a minimal writer
// (one uncompressed block, one node). Header layout as already specified in doc 08 §1.3; this file adds
// the data-block half that doc 08's directory reader skipped. Not a game loader -- an instrument.
using System.Text;

sealed class FsNode
{
    public string Path = "";
    public uint Flags;
    public byte[] Data = Array.Empty<byte>();
}

sealed class FsBundle
{
    public uint FormatVersion;
    public string MinPlayer = "", UnityVersion = "";
    public List<FsNode> Nodes = new();
    public List<uint> BlockCompression = new();
}

static class UnityFS
{
    sealed class BE
    {
        public byte[] B; public int P;
        public BE(byte[] b, int p = 0) { B = b; P = p; }
        public uint U32() { uint v = (uint)(B[P] << 24 | B[P + 1] << 16 | B[P + 2] << 8 | B[P + 3]); P += 4; return v; }
        public ushort U16() { ushort v = (ushort)(B[P] << 8 | B[P + 1]); P += 2; return v; }
        public long I64() { long v = 0; for (int i = 0; i < 8; i++) v = (v << 8) | B[P + i]; P += 8; return v; }
        public string CStr() { int s = P; while (B[P] != 0) P++; var r = Encoding.UTF8.GetString(B, s, P - s); P++; return r; }
    }

    public static byte[] Lz4(byte[] src, int srcOff, int srcLen, int dstLen)
    {
        var dst = new byte[dstLen];
        int i = srcOff, end = srcOff + srcLen, o = 0;
        while (i < end)
        {
            int token = src[i++];
            int lit = token >> 4;
            if (lit == 15) { int b; do { b = src[i++]; lit += b; } while (b == 255); }
            if (lit > 0) { Buffer.BlockCopy(src, i, dst, o, lit); i += lit; o += lit; }
            if (i >= end) break;
            int offset = src[i] | (src[i + 1] << 8); i += 2;
            int match = token & 0xF;
            if (match == 15) { int b; do { b = src[i++]; match += b; } while (b == 255); }
            match += 4;
            int from = o - offset;
            for (int k = 0; k < match; k++) dst[o + k] = dst[from + k];
            o += match;
        }
        if (o != dstLen) throw new InvalidDataException($"LZ4 produced {o} bytes, expected {dstLen}");
        return dst;
    }

    // LZMA-alone stream without the 8-byte size field: 5 property bytes, then the range-coded data.
    static byte[] Lzma(byte[] src, int off, int len, int dstLen)
    {
        var dec = new SevenZip.Compression.LZMA.Decoder();
        dec.SetDecoderProperties(src.AsSpan(off, 5).ToArray());
        var input = new MemoryStream(src, off + 5, len - 5);
        var output = new MemoryStream(dstLen);
        dec.Code(input, output, len - 5, dstLen, null);
        if (output.Length != dstLen) throw new InvalidDataException($"LZMA produced {output.Length}, expected {dstLen}");
        return output.ToArray();
    }

    public static bool IsUnityFS(string path)
    {
        using var f = File.OpenRead(path);
        var h = new byte[8];
        return f.Read(h, 0, 8) == 8 && Encoding.ASCII.GetString(h, 0, 7) == "UnityFS" && h[7] == 0;
    }

    public static FsBundle Read(string path)
    {
        var b = File.ReadAllBytes(path);
        var r = new BE(b);
        if (r.CStr() != "UnityFS") throw new InvalidDataException("not UnityFS");
        var fb = new FsBundle { FormatVersion = r.U32(), MinPlayer = r.CStr(), UnityVersion = r.CStr() };
        long total = r.I64();
        if (total != b.Length) throw new InvalidDataException($"declared size {total} != file size {b.Length}");
        uint cInfo = r.U32(), uInfo = r.U32(), flags = r.U32();
        if (fb.FormatVersion >= 7) r.P = (r.P + 15) & ~15;
        int infoOff = (flags & 0x80) != 0 ? b.Length - (int)cInfo : r.P;
        byte[] info = (flags & 0x3F) switch
        {
            0 => b.AsSpan(infoOff, (int)uInfo).ToArray(),
            2 or 3 => Lz4(b, infoOff, (int)cInfo, (int)uInfo),
            var c => throw new InvalidDataException($"blocks-info compression {c}"),
        };
        int dataOff = (flags & 0x80) != 0 ? r.P : infoOff + (int)cInfo;

        var q = new BE(info, 16);
        int nBlocks = (int)q.U32();
        var blocks = new List<(uint u, uint c, ushort f)>();
        for (int i = 0; i < nBlocks; i++) blocks.Add((q.U32(), q.U32(), q.U16()));
        int nNodes = (int)q.U32();
        var nodes = new List<(long off, long size, uint flags, string path)>();
        for (int i = 0; i < nNodes; i++) nodes.Add((q.I64(), q.I64(), q.U32(), q.CStr()));

        long totalU = blocks.Sum(x => (long)x.u);
        var data = new byte[totalU];
        long o = 0; int p = dataOff;
        foreach (var bl in blocks)
        {
            uint comp = bl.f & 0x3Fu;
            fb.BlockCompression.Add(comp);
            byte[] chunk = comp switch
            {
                0 => b.AsSpan(p, (int)bl.c).ToArray(),
                1 => Lzma(b, p, (int)bl.c, (int)bl.u),
                2 or 3 => Lz4(b, p, (int)bl.c, (int)bl.u),
                _ => throw new InvalidDataException($"block compression {comp}"),
            };
            Buffer.BlockCopy(chunk, 0, data, (int)o, chunk.Length);
            o += bl.u; p += (int)bl.c;
        }
        foreach (var n in nodes)
            fb.Nodes.Add(new FsNode { Path = n.path, Flags = n.flags, Data = data.AsSpan((int)n.off, (int)n.size).ToArray() });
        return fb;
    }

    // Format-6 container, one uncompressed block, blocks-info inline after the header, one node.
    public static byte[] Write(string unityVersion, string nodePath, byte[] payload, uint nodeFlags = 4)
    {
        var info = new MemoryStream();
        void W32(Stream s, uint v) { s.WriteByte((byte)(v >> 24)); s.WriteByte((byte)(v >> 16)); s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v); }
        void W16(Stream s, ushort v) { s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v); }
        void W64(Stream s, long v) { for (int i = 7; i >= 0; i--) s.WriteByte((byte)(v >> (8 * i))); }
        void WStr(Stream s, string v) { var x = Encoding.UTF8.GetBytes(v); s.Write(x); s.WriteByte(0); }

        info.Write(new byte[16]);
        W32(info, 1);
        W32(info, (uint)payload.Length); W32(info, (uint)payload.Length); W16(info, 0);
        W32(info, 1);
        W64(info, 0); W64(info, payload.Length); W32(info, nodeFlags); WStr(info, nodePath);
        var infoBytes = info.ToArray();

        var head = new MemoryStream();
        WStr(head, "UnityFS"); W32(head, 6); WStr(head, "5.x.x"); WStr(head, unityVersion);
        long total = head.Length + 8 + 12 + infoBytes.Length + payload.Length;
        W64(head, total);
        W32(head, (uint)infoBytes.Length); W32(head, (uint)infoBytes.Length);
        W32(head, 0x40);   // combined blocks+directory info, no compression
        head.Write(infoBytes);
        head.Write(payload);
        if (head.Length != total) throw new InvalidOperationException("size arithmetic");
        return head.ToArray();
    }
}
