// Isolate unknown chunk sizes.
// Known exact extents: 0 (4 bytes, child follows), 7 (mesh), 25 (wrapper+mesh), 22 (18+4k).
// Walk a span consuming known chunks; when an unknown tag is reached, the remaining bytes
// (minus a trailing tag-0 if a child follows) bound that chunk. Modal value per tag = its size.
static class Sizes
{
    public static long ChunkEnd(byte[] b, int p, int e, out uint tag, out bool known)
    {
        tag = BitConverter.ToUInt32(b, p); known = true;
        switch (tag)
        {
            case 0: return p + 4;                                  // child object begins right after
            case 24: { var r = new R(b, p + 4); if (r.Str() == null) { known = false; return -1; }
                       if (!r.Can(4)) { known = false; return -1; } r.U32(); return r.P; }
            case 7:  { long me = Next.MeshEnd(b, p, e); if (me < 0) { known = false; return -1; } return me; }
            case 25: { long me = T25End(b, p, e); if (me < 0) { known = false; return -1; } return me; }
            case 22: { long t = T22End(b, p, e); if (t < 0) { known = false; return -1; } return t; }
            default: known = false; return -1;
        }
    }

    static readonly Dictionary<uint,int> Comps = new(){ {14,3},{15,2},{16,2},{17,3},{18,4} };

    static long T25End(byte[] b, int s, int e)
    {
        if (s + 22 > e) return -1;
        if (BitConverter.ToUInt32(b, s + 6) != 13 || BitConverter.ToUInt32(b, s + 18) != 14) return -1;
        uint vc = BitConverter.ToUInt32(b, s + 10), sub = BitConverter.ToUInt32(b, s + 14);
        if (vc < 1 || vc > 400000 || sub < 1 || sub > 16) return -1;
        long p = s + 18;
        while (true) {
            if (p + 4 > e) return -1;
            uint t = BitConverter.ToUInt32(b, (int)p);
            if (t == 19) { p += 4; break; }
            if (!Comps.TryGetValue(t, out int c)) return -1;
            p += 4 + (long)vc * c * 4;
        }
        var r = new R(b, (int)p);
        for (uint i = 0; i < sub; i++) {
            if (!r.Can(4)) return -1;
            uint cnt = r.U32();
            if (cnt == 0 || cnt % 3 != 0 || !r.Can((int)cnt * 4)) return -1;
            for (uint k = 0; k < cnt; k++) if (r.U32() >= vc) return -1;
        }
        return r.P;
    }

    // [22][u32=8][6 bytes][u32][u32 * k]  -> size 18 + 4k. k is not stored, so the extent is only
    // determinable when the chunk is last in its span; return -1 otherwise.
    static long T22End(byte[] b, int s, int e)
    {
        if (s + 18 > e) return -1;
        if (BitConverter.ToUInt32(b, s + 4) != 8) return -1;
        return -1;   // variable, resolved externally
    }

    public static void Run(string[] files)
    {
        var sizes = new Dictionary<uint, Dictionary<long,int>>();
        var reachable = new Dictionary<uint,int>();
        int spans = 0, fullyKnown = 0;
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            int treeEnd = Anchor.ObjectTreeEnd(b);
            foreach (var (s, e) in MeshProbe.EnumSpans(b, treeEnd))
            {
                spans++;
                int p = s;
                bool childTail = (e - 4 >= s) && BitConverter.ToUInt32(b, e - 4) == 0;
                int limit = childTail ? e - 4 : e;
                while (p < limit)
                {
                    long end = ChunkEnd(b, p, e, out uint tag, out bool known);
                    reachable[tag] = reachable.TryGetValue(tag, out var rc) ? rc + 1 : 1;
                    if (!known || end < 0 || end > limit)
                    {
                        long span = limit - p;
                        if (!sizes.TryGetValue(tag, out var d)) sizes[tag] = d = new();
                        d[span] = d.TryGetValue(span, out var q) ? q + 1 : 1;
                        break;
                    }
                    p = (int)end;
                }
                if (p == limit) fullyKnown++;
            }
        }
        Console.WriteLine($"spans: {spans}   fully consumed with known chunks: {fullyKnown}\n");
        Console.WriteLine("tags reached while walking:");
        foreach (var kv in reachable.OrderByDescending(x => x.Value)) Console.WriteLine($"   tag {kv.Key,4} x{kv.Value}");
        Console.WriteLine("\nbounding size for each unresolved tag (bytes remaining when first hit; modal value is the likely exact size):");
        foreach (var kv in sizes.OrderBy(x => x.Key))
        {
            var top = kv.Value.OrderByDescending(x => x.Value).Take(6).Select(x => $"{x.Key}x{x.Value}");
            int tot = kv.Value.Values.Sum();
            long min = kv.Value.Keys.Min();
            Console.WriteLine($"   tag {kv.Key,4}  n={tot,-6} min={min,-8} top: {string.Join("  ", top)}");
        }
    }
}
