// Diagnostic for one 4-byte ambiguity that turns out to matter for tree shape, not for
// byte counts: doc 02 SS8.10 reads the tag-2 (animation) chunk trailer as
// `string defaultClipName; uint32; byte`. An alternative reading is
// `string defaultClipName; byte`, with the "uint32" actually being the *next* chunk tag
// word (typically a tag-0 child marker) sitting immediately after the chunk.
//
// Both readings consume identical total bytes whenever a tag-0 follows, which is why the
// corpus-wide byte-exactness figures cannot choose between them -- but they disagree about
// whether the object after a tag-2 chunk is a marked child or a "naked" continuation
// (doc 02 SS8.9), i.e. exactly the ambiguity doc 02 SS10 item 2 is about.
//
// This mode walks the object tree, stops at every tag-2 chunk, and reports what sits in
// those five bytes and what the next token reads as under each candidate.
//
// Usage: t2trail
static class T2Trail
{
    static readonly HashSet<uint> KnownTags = new(){0,1,2,7,8,9,10,12,22,23,24,25,26,27,28,29,30,31,32};

    // Position just after the default-clip-name string of a tag-2 chunk, or -1.
    static int AfterClipName(byte[] b, int start, int limit)
    {
        int p = start + 4;
        if (p + 4 > limit) return -1;
        uint clips = BitConverter.ToUInt32(b, p); p += 4;
        if (clips == 0 || clips > 64) return -1;
        for (uint c = 0; c < clips; c++)
        {
            if (T2Parse.StrictStr(b, ref p, limit) == null) return -1;
            if (p + 32 > limit) return -1;
            p += 28;
            uint curves = BitConverter.ToUInt32(b, p); p += 4;
            if (curves > 8192) return -1;
            for (uint k = 0; k < curves; k++)
            {
                if (T2Parse.StrictStr(b, ref p, limit) == null) return -1;
                if (T2Parse.StrictStr(b, ref p, limit) == null) return -1;
                if (p + 16 > limit) return -1;
                p += 12;
                uint keys = BitConverter.ToUInt32(b, p); p += 4;
                if (keys > 200000) return -1;
                long need = (long)keys * 20;
                if (p + need > limit) return -1;
                p += (int)need;
            }
        }
        if (T2Parse.StrictStr(b, ref p, limit) == null) return -1;
        return p;
    }

    static readonly Dictionary<uint,int> u32AtS = new();
    static readonly Dictionary<int,int> byteAtS4 = new();
    static readonly Dictionary<int,int> byteAtS = new();
    static readonly Dictionary<string,int> nextUnderA = new();
    static readonly Dictionary<string,int> nextUnderB = new();
    static int chunks;

    static string Classify(byte[] b, int at, int limit)
    {
        if (at + 4 > limit) return "treeEnd";
        uint t = BitConverter.ToUInt32(b, at);
        if (KnownTags.Contains(t)) return $"tag{t}";
        if (Header.Try(b, at, limit, out _)) return "nakedHeader";
        return $"other(0x{t:X8})";
    }

    static void Bump<T>(Dictionary<T,int> d, T k) where T : notnull => d[k] = d.TryGetValue(k, out var c) ? c + 1 : 1;

    static long Walk(byte[] b, int p, int limit)
    {
        if (!Header.TryLoose(b, p, limit, out int q)) return -1;
        uint lastVc = 0;
        while (true)
        {
            if (q + 4 > limit) return q;
            uint tag = BitConverter.ToUInt32(b, q);
            if (tag == 0)
            {
                long c = Walk(b, q + 4, limit);
                if (c < 0) return q;
                q = (int)c; continue;
            }
            if (KnownTags.Contains(tag))
            {
                if (tag == 2)
                {
                    int s = AfterClipName(b, q, limit);
                    if (s > 0 && s + 5 <= limit)
                    {
                        chunks++;
                        Bump(u32AtS, BitConverter.ToUInt32(b, s));
                        Bump(byteAtS, (int)b[s]);
                        Bump(byteAtS4, (int)b[s + 4]);
                        Bump(nextUnderA, Classify(b, s + 5, limit));
                        Bump(nextUnderB, Classify(b, s + 1, limit));
                    }
                }
                long end = Xform.ChunkEnd(b, q, limit, ref lastVc);
                if (end < 0 || end > limit) return q;
                q = (int)end; continue;
            }
            if (Header.Try(b, q, limit, out _))
            {
                long c = Walk(b, q, limit);
                if (c < 0) return q;
                q = (int)c; continue;
            }
            return q;
        }
    }

    public static void Run(string[] files)
    {
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            if (b.Length < 12) continue;
            int treeEnd = Anchor.ObjectTreeEnd(b);
            int rootAt = 8;
            if (T2Parse.StrictStr(b, ref rootAt, treeEnd) == null) continue;
            Walk(b, rootAt, treeEnd);
        }
        void Show<T>(string what, Dictionary<T,int> d) where T : notnull =>
            Console.WriteLine($"  {what,-46} {string.Join("  ", d.OrderByDescending(x => x.Value).Take(8).Select(x => $"{x.Key}x{x.Value}"))}");
        Console.WriteLine($"tag-2 chunks reached by the walk: {chunks}");
        Show("u32 at s (doc: a field; alt: the next tag)", u32AtS);
        Show("byte at s   (alt: the trailing byte)", byteAtS);
        Show("byte at s+4 (doc: the trailing byte)", byteAtS4);
        Show("next token under doc reading (s+5)", nextUnderA);
        Show("next token under alt reading (s+1)", nextUnderB);
    }
}
