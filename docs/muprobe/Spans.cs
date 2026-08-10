// Chunk payload-size discovery.
// Objects are recognisable by a strong signature: name string, 40 bytes of transform floats,
// then literal u32 24, then a tag string, then a layer < 32. Locating every object header
// partitions the object tree into chunk spans whose lengths reveal each chunk's payload size.
using System.Text;

static class Spans
{
    public static bool LooksLikeObjectHeader(byte[] b, int o, out int afterTag24, out string name)
    {
        afterTag24 = -1; name = "";
        var r = new R(b, o);
        var n = r.Str();
        if (n == null || n.Length < 1) return false;
        if (!r.Can(40 + 4)) return false;
        // transform: 10 floats, all finite; quaternion components within [-1.01, 1.01]
        int tOff = r.P;
        for (int i = 0; i < 10; i++)
        {
            float f = BitConverter.ToSingle(b, tOff + i * 4);
            if (float.IsNaN(f) || float.IsInfinity(f)) return false;
            if (i >= 3 && i <= 6 && Math.Abs(f) > 1.01f) return false;
        }
        r.P = tOff + 40;
        if (r.U32() != 24) return false;
        var tag = r.Str(); if (tag == null) return false;
        if (!r.Can(4)) return false;
        uint layer = r.U32(); if (layer > 31) return false;
        afterTag24 = r.P; name = n;
        return true;
    }

    public static void Run(string[] files)
    {
        // tag -> spanLength -> count
        var stats = new Dictionary<uint, Dictionary<int, int>>();
        var perVer = new Dictionary<string, int>();
        int objects = 0, spans = 0;

        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            uint ver = BitConverter.ToUInt32(b, 4);
            int treeEnd = Anchor.ObjectTreeEnd(b);

            // locate object headers
            var heads = new List<(int start, int afterTag24)>();
            for (int o = 8; o < treeEnd; o++)
                if (LooksLikeObjectHeader(b, o, out int aft, out _)) heads.Add((o, aft));

            // de-overlap: keep headers that don't start inside a previous header's own bytes
            var kept = new List<(int start, int afterTag24)>();
            int guard = -1;
            foreach (var h in heads)
            {
                if (h.start < guard) continue;
                kept.Add(h); guard = h.afterTag24;
            }
            objects += kept.Count;

            for (int i = 0; i < kept.Count; i++)
            {
                int spanStart = kept[i].afterTag24;
                int spanEnd = (i + 1 < kept.Count) ? kept[i + 1].start : treeEnd;
                if (spanEnd <= spanStart) continue;
                if (spanEnd - spanStart < 4) continue;
                uint tag = BitConverter.ToUInt32(b, spanStart);
                int len = spanEnd - spanStart;
                if (!stats.TryGetValue(tag, out var d)) stats[tag] = d = new();
                d[len] = d.TryGetValue(len, out var c) ? c + 1 : 1;
                spans++;
                string vk = $"{ver}:{tag}";
                perVer[vk] = perVer.TryGetValue(vk, out var vc) ? vc + 1 : 1;
            }
        }

        Console.WriteLine($"objects located: {objects}   chunk spans: {spans}\n");
        Console.WriteLine("tag   distinct span lengths   most common lengths (len x count)");
        foreach (var kv in stats.OrderBy(k => k.Key))
        {
            var top = kv.Value.OrderByDescending(x => x.Value).Take(5)
                        .Select(x => $"{x.Key}x{x.Value}");
            Console.WriteLine($"{kv.Key,4}   {kv.Value.Count,6}                {string.Join("  ", top)}");
        }

        Console.WriteLine("\nfixed-size candidates (a single span length dominates >=90% of samples):");
        foreach (var kv in stats.OrderBy(k => k.Key))
        {
            int total = kv.Value.Values.Sum();
            var best = kv.Value.OrderByDescending(x => x.Value).First();
            if (total >= 5 && best.Value * 100 / total >= 90)
                Console.WriteLine($"   tag {kv.Key,3}: payload+tag = {best.Key} bytes  ({best.Value}/{total})");
        }

        Console.WriteLine("\ntag presence by version (ver:tag x count):");
        foreach (var kv in perVer.OrderBy(k => int.Parse(k.Key.Split(':')[0])).ThenBy(k => int.Parse(k.Key.Split(':')[1])))
            Console.WriteLine($"   {kv.Key,8}  x{kv.Value}");
    }
}

static class Anchor
{
    public static int FindTextureTable(byte[] b)
    {
        for (int o = 12; o + 8 <= b.Length; o++)
        {
            if (BitConverter.ToUInt32(b, o) != 12) continue;
            var r = new R(b, o + 4);
            if (!r.Can(4)) continue;
            uint count = r.U32();
            if (count == 0 || count > 64) continue;
            bool ok = true;
            for (uint i = 0; i < count; i++)
            {
                if (r.Str() == null) { ok = false; break; }
                if (!r.Can(4)) { ok = false; break; }
                r.U32();
            }
            if (ok && r.P == b.Length) return o;
        }
        return -1;
    }

    public static int FindMatStart(byte[] b, int limit)
    {
        for (int o = limit - 8; o >= 12; o--)
        {
            if (BitConverter.ToUInt32(b, o) != 10) continue;
            var r = new R(b, o + 4);
            uint count = r.U32();
            if (count == 0 || count > 256) continue;
            if (r.PeekStr() == null) continue;
            return o;
        }
        return -1;
    }

    public static int ObjectTreeEnd(byte[] b)
    {
        int tex = FindTextureTable(b);
        int mat = FindMatStart(b, tex > 0 ? tex : b.Length);
        if (mat > 0) return mat;
        if (tex > 0) return tex;
        return b.Length;
    }
}
