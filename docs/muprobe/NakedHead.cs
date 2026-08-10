// Object chunk-list termination, rule "nakedhead": tag 0 introduces a genuine nested
// child; a bare, unmarked valid object header appearing where a chunk tag was expected
// also descends (as a child of whoever currently holds the cursor) -- no 0 needed. Uses
// the shared tolerant Header check so objects with the extra trailing float (see Header.cs)
// are recognised whether or not they're 0-prefixed.
static class NakedHead
{
    static readonly HashSet<uint> KnownTags = new(){0,1,2,7,8,9,10,12,22,23,24,25,26,27,28,29,30,31,32};

    static long Obj(byte[] b, int p, int limit, ref int objects, ref int maxDepth, int depth)
    {
        if (depth > maxDepth) maxDepth = depth;
        if (depth > 400) return -1;
        if (!Header.TryLoose(b, p, limit, out int q)) return -1;
        objects++;
        Walk.LastVertexCount = 0;
        while (true)
        {
            if (q + 4 > limit) return q;
            uint tag = BitConverter.ToUInt32(b, q);
            if (tag == 0)
            {
                long child = Obj(b, q + 4, limit, ref objects, ref maxDepth, depth + 1);
                if (child < 0) return q;
                q = (int)child; continue;
            }
            if (KnownTags.Contains(tag))
            {
                long end = Walk.ChunkEnd(b, q, limit, out _);
                if (end < 0 || end > limit) return q;
                q = (int)end; continue;
            }
            if (Header.Try(b, q, limit, out _))
            {
                long child = Obj(b, q, limit, ref objects, ref maxDepth, depth + 1);
                if (child < 0) return q;
                q = (int)child; continue;
            }
            return q;
        }
    }

    public static void Run(string[] files)
    {
        int total = 0, byteExact = 0, objExact = 0, both = 0, parseFail = 0;
        var gapHist = new Dictionary<long,int>();
        var mismatchExamples = new List<string>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            int treeEnd = Anchor.ObjectTreeEnd(b);
            int rootAt = 8;
            if (T2Parse.StrictStr(b, ref rootAt, treeEnd) == null) { parseFail++; continue; }

            int trueCount = 0, guard = -1;
            for (int o = rootAt; o < treeEnd; o++)
                if (Spans.LooksLikeObjectHeader(b, o, out int aft, out _))
                {
                    if (o < guard) continue;
                    trueCount++; guard = aft;
                }

            total++;
            int objs = 0, maxDepth = 0;
            long got = Obj(b, rootAt, treeEnd, ref objs, ref maxDepth, 1);
            if (got < 0) { parseFail++; continue; }
            bool be = got == treeEnd;
            bool oe = objs == trueCount;
            if (be) byteExact++;
            if (oe) objExact++;
            if (be && oe) both++;
            if (!be)
            {
                long g = treeEnd - got;
                gapHist[g] = gapHist.TryGetValue(g, out var c) ? c + 1 : 1;
                if (mismatchExamples.Count < 15) mismatchExamples.Add($"{f}: got={got} treeEnd={treeEnd} gap={g} objs={objs} trueCount={trueCount} maxDepth={maxDepth}");
            }
        }
        Console.WriteLine("rule: nakedhead (tag0=child; unrecognised-but-valid-header = also descend, no 0 needed)");
        Console.WriteLine($"   files={total}  parseFail={parseFail}  byteExact={byteExact}  objCountExact={objExact}  BOTH={both}");
        if (gapHist.Count > 0)
            Console.WriteLine($"   leftover-byte gaps: {string.Join("  ", gapHist.OrderByDescending(x => x.Value).Take(8).Select(x => $"{x.Key}x{x.Value}"))}");
        if (mismatchExamples.Count > 0)
        {
            Console.WriteLine("\n   remaining short-file examples:");
            foreach (var e in mismatchExamples) Console.WriteLine($"     {e}");
        }
    }
}
