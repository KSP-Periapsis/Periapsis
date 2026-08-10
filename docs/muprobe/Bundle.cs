// UnityFS bundle directory reader.
// Reads the header, decompresses the blocks-info block, and lists the contained nodes.
// LZ4 block decompression is implemented inline (the format is small and unencumbered).
using System.Text;

static class Bundle
{
    // ---- big-endian primitives: UnityFS headers are big-endian ----
    class BE
    {
        public byte[] B; public int P;
        public BE(byte[] b, int p = 0) { B = b; P = p; }
        public uint U32() { uint v = (uint)(B[P] << 24 | B[P+1] << 16 | B[P+2] << 8 | B[P+3]); P += 4; return v; }
        public ushort U16() { ushort v = (ushort)(B[P] << 8 | B[P+1]); P += 2; return v; }
        public long I64() { long v = 0; for (int i = 0; i < 8; i++) v = (v << 8) | B[P + i]; P += 8; return v; }
        public string CStr() { int s = P; while (P < B.Length && B[P] != 0) P++; var r = Encoding.UTF8.GetString(B, s, P - s); P++; return r; }
    }

    // ---- LZ4 block format decompression ----
    static byte[] Lz4(byte[] src, int srcOff, int srcLen, int dstLen)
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
            int offset = src[i] | (src[i+1] << 8); i += 2;
            int match = token & 0xF;
            if (match == 15) { int b; do { b = src[i++]; match += b; } while (b == 255); }
            match += 4;
            int from = o - offset;
            for (int k = 0; k < match; k++) dst[o + k] = dst[from + k];   // may overlap
            o += match;
        }
        return dst;
    }

    public class Info
    {
        public string UnityVersion = "", MinPlayer = "";
        public uint Flags;
        public long Size;
        public List<(string path, long size)> Nodes = new();
        public int BlockCount;
        public string? Error;
    }

    public static Info Read(string path)
    {
        var info = new Info();
        var b = File.ReadAllBytes(path);
        try
        {
            var r = new BE(b, 0);
            if (r.CStr() != "UnityFS") { info.Error = "not UnityFS"; return info; }
            r.U32();                          // format version
            info.MinPlayer = r.CStr();
            info.UnityVersion = r.CStr();
            info.Size = r.I64();
            uint compInfo = r.U32();
            uint uncompInfo = r.U32();
            info.Flags = r.U32();

            int infoOff = r.P;
            if ((info.Flags & 0x80) != 0) infoOff = (int)(b.Length - compInfo);   // blocks info at end

            byte[] blocks;
            uint compression = info.Flags & 0x3F;
            if (compression == 0)
                blocks = b.Skip(infoOff).Take((int)uncompInfo).ToArray();
            else if (compression == 2 || compression == 3)
                blocks = Lz4(b, infoOff, (int)compInfo, (int)uncompInfo);
            else { info.Error = $"unsupported blocksInfo compression {compression} (LZMA)"; return info; }

            var q = new BE(blocks, 16);       // skip 16-byte hash
            uint nBlocks = q.U32();
            info.BlockCount = (int)nBlocks;
            for (uint i = 0; i < nBlocks; i++) { q.U32(); q.U32(); q.U16(); }
            uint nNodes = q.U32();
            for (uint i = 0; i < nNodes; i++)
            {
                q.I64();                       // offset
                long sz = q.I64();
                q.U32();                       // flags
                string p = q.CStr();
                info.Nodes.Add((p, sz));
            }
        }
        catch (Exception ex) { info.Error = ex.GetType().Name; }
        return info;
    }

    public static void Run(string root)
    {
        var files = Directory.GetFiles(root, "*.ksp", SearchOption.AllDirectories);
        int ok = 0, failed = 0;
        var comp = new Dictionary<uint,int>();
        var errs = new Dictionary<string,int>();
        var byUnity = new Dictionary<string,int>();
        var interesting = new List<string>();
        foreach (var f in files)
        {
            var i = Bundle.Read(f);
            comp[i.Flags & 0x3F] = comp.TryGetValue(i.Flags & 0x3F, out var c) ? c + 1 : 1;
            byUnity[i.UnityVersion] = byUnity.TryGetValue(i.UnityVersion, out var u) ? u + 1 : 1;
            if (i.Error != null) { failed++; errs[i.Error] = errs.TryGetValue(i.Error, out var e) ? e + 1 : 1; continue; }
            ok++;
            string name = Path.GetFileName(f);
            if (name.StartsWith("squadcore") || name.StartsWith("serenity") || name.StartsWith("makinghistory") || name.StartsWith("kspfonts"))
                interesting.Add($"  {name,-26} unity={i.UnityVersion,-12} blocks={i.BlockCount,-3} nodes={i.Nodes.Count}: " +
                                string.Join(", ", i.Nodes.Select(n => $"{n.path} ({n.size/1024}KB)")));
        }
        Console.WriteLine($"bundles: {files.Length}   directory read OK: {ok}   failed: {failed}\n");
        Console.WriteLine("blocksInfo compression (flags & 0x3F):");
        foreach (var kv in comp.OrderByDescending(x=>x.Value)) Console.WriteLine($"   {kv.Key} ({(kv.Key==0?"none":kv.Key==1?"LZMA":kv.Key==2?"LZ4":kv.Key==3?"LZ4HC":"?")})  x{kv.Value}");
        if (errs.Count>0){Console.WriteLine("\nerrors:");foreach(var kv in errs.OrderByDescending(x=>x.Value))Console.WriteLine($"   {kv.Key} x{kv.Value}");}
        Console.WriteLine("\nproducing Unity versions:");
        foreach (var kv in byUnity.OrderByDescending(x=>x.Value)) Console.WriteLine($"   {kv.Key,-14} x{kv.Value}");
        Console.WriteLine("\ncore / non-encyclopaedia bundles:");
        foreach (var s in interesting.OrderBy(x=>x)) Console.WriteLine(s);
    }
}
