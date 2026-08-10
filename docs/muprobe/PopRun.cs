// Hypothesis: object nesting isn't marked by a per-object terminator or count at all.
// Tag 0 is a POP signal. A maximal run of N consecutive tag-0 words means "pop N-1
// ancestor levels, then the Nth zero introduces (attaches+descends into) a new object
// as a child of whichever ancestor is now on top." run=1 => plain next child, no pop.
// A pop is unambiguous to detect by lookahead: after consuming a real object's bytes,
// the next 4 bytes as a little-endian u32 can only read as exactly 0 if it truly is
// another pop marker -- a real object's leading string-length byte is always 1..255,
// so it can never alias to a zero u32 word.
static class PopRun
{
    static readonly HashSet<uint> KnownTags = new(){0,1,2,7,8,9,10,12,22,23,24,25,26,27,28,29,30,31,32};

    // Returns final position, or -1 on hard parse failure.
    // objects: total object records created (including root). trueDepthOk: false if we
    // ever tried to pop past the root (structural inconsistency).
    static long Parse(byte[] b, int rootAt, int limit, out int objects, out bool depthOk, out int maxDepth)
    {
        objects = 0; depthOk = true; maxDepth = 0;
        int q = rootAt;
        if (T2Parse.StrictStr(b, ref q, limit) == null) return -1;   // root name
        if (q + 40 > limit) return -1;
        q += 40;                                                     // root transform
        objects = 1;
        int depth = 1;
        Walk.LastVertexCount = 0;
        while (true)
        {
            if (q + 4 > limit) return q;
            uint tag = BitConverter.ToUInt32(b, q);
            if (tag == 0)
            {
                if (q + 8 <= limit && BitConverter.ToUInt32(b, q + 4) == 0)
                {
                    // pure pop
                    q += 4;
                    depth--;
                    if (depth < 1) { depthOk = false; return q - 4; }   // popped past root
                    continue;
                }
                // descend: consume the 0, then parse the new object's name+transform
                int nq = q + 4;
                if (T2Parse.StrictStr(b, ref nq, limit) == null) return q;   // not really an object -> stop here
                if (nq + 40 > limit) return q;
                nq += 40;
                q = nq;
                depth++;
                if (depth > maxDepth) maxDepth = depth;
                objects++;
                continue;
            }
            if (!KnownTags.Contains(tag)) return q;
            long end = Walk.ChunkEnd(b, q, limit, out _);
            if (end < 0 || end > limit) return q;
            q = (int)end;
        }
    }

    public static void Run(string[] files)
    {
        int total = 0, byteExact = 0, objExact = 0, both = 0, parseFail = 0, depthBad = 0;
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
            long got = Parse(b, rootAt, treeEnd, out int objs, out bool depthOk, out int maxDepth);
            if (!depthOk) depthBad++;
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
                if (trueCount > 15 && mismatchExamples.Count < 15) mismatchExamples.Add($"{f}: got={got} treeEnd={treeEnd} gap={g} objs={objs} trueCount={trueCount} maxDepth={maxDepth}");
            }
        }
        Console.WriteLine("rule: poprun (tag 0 = pop; a zero not immediately followed by another zero descends+attaches)");
        Console.WriteLine($"   files={total}  parseFail={parseFail}  poppedPastRoot={depthBad}  byteExact={byteExact}  objCountExact={objExact}  BOTH={both}");
        if (gapHist.Count > 0)
            Console.WriteLine($"   leftover-byte gaps: {string.Join("  ", gapHist.OrderByDescending(x => x.Value).Take(8).Select(x => $"{x.Key}x{x.Value}"))}");
        if (mismatchExamples.Count > 0)
        {
            Console.WriteLine("\n   examples of short files:");
            foreach (var e in mismatchExamples) Console.WriteLine($"     {e}");
        }
    }
}
