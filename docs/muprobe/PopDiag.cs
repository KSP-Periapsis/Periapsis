// Find the FIRST point where the poprun parser's cursor diverges from ground truth
// (an independently-found real object header), in one representative "short" file,
// and dump the raw bytes there for manual inspection.
static class PopDiag
{
    static readonly HashSet<uint> KnownTags = new(){0,1,2,7,8,9,10,12,22,23,24,25,26,27,28,29,30,31,32};

    public static void Run(string[] files, string target)
    {
        var f = files.First(x => Path.GetFileName(x).Equals(target, StringComparison.OrdinalIgnoreCase)
                               || x.EndsWith(target, StringComparison.OrdinalIgnoreCase));
        var b = File.ReadAllBytes(f);
        int treeEnd = Anchor.ObjectTreeEnd(b);
        int rootAt = 8;
        T2Parse.StrictStr(b, ref rootAt, treeEnd);

        // ground truth: every real header position, in order
        var heads = new List<(int start,int afterTag24,string name)>();
        int guard = -1;
        for (int o = rootAt; o < treeEnd; o++)
        {
            if (!Spans.LooksLikeObjectHeader(b, o, out int aft, out string nm)) continue;
            if (o < guard) continue;
            heads.Add((o, aft, nm)); guard = aft;
        }
        Console.WriteLine($"file={Path.GetFileName(f)}  len={b.Length}  treeEnd={treeEnd}  rootAt={rootAt}  trueHeaders={heads.Count}");

        var headSet = heads.Select(h => h.start).ToHashSet();

        int q = rootAt;
        if (T2Parse.StrictStr(b, ref q, treeEnd) == null) { Console.WriteLine("root name parse failed"); return; }
        if (q + 40 > treeEnd) { Console.WriteLine("root transform out of range"); return; }
        int rootHeaderPos = q; // start of root's own transform data... actually root "start" per LooksLikeObjectHeader convention is at the name, matching heads[0].start ~ rootAt
        q += 40;
        int depth = 1;
        int objCount = 1;
        int headIdx = 0; // heads[0] should correspond to the root itself
        if (heads.Count > 0 && heads[0].start == rootAt) headIdx = 1;
        Walk.LastVertexCount = 0;
        int steps = 0;
        while (q < treeEnd && steps++ < 200000)
        {
            if (q + 4 > treeEnd) { Console.WriteLine($"ran off end at q={q}"); return; }
            uint tag = BitConverter.ToUInt32(b, q);
            if (tag == 0)
            {
                if (q + 8 <= treeEnd && BitConverter.ToUInt32(b, q + 4) == 0)
                {
                    q += 4; depth--;
                    if (depth < 1) { Console.WriteLine($"popped past root at q={q}"); return; }
                    continue;
                }
                int nq = q + 4;
                int objStart = nq;
                if (T2Parse.StrictStr(b, ref nq, treeEnd) == null)
                {
                    Console.WriteLine($"@{q}: zero not followed by valid object name -- STOP (this is the current termination wall)");
                    DumpContext(b, q, treeEnd, heads, headIdx);
                    return;
                }
                if (nq + 40 > treeEnd) { Console.WriteLine($"@{q}: object transform out of range"); return; }
                nq += 40;
                // cross-check against ground truth
                if (headIdx < heads.Count && heads[headIdx].start == objStart)
                {
                    headIdx++;
                }
                else
                {
                    Console.WriteLine($"@{q}: descended to objStart={objStart}, but next true header is {(headIdx<heads.Count?heads[headIdx].start.ToString():"<<none left>>")} -- MISMATCH");
                    DumpContext(b, q, treeEnd, heads, headIdx);
                    return;
                }
                q = nq; depth++; objCount++;
                continue;
            }
            if (!KnownTags.Contains(tag))
            {
                Console.WriteLine($"@{q}: unrecognized tag {tag} -- STOP (this is the current termination wall)");
                DumpContext(b, q, treeEnd, heads, headIdx);
                return;
            }
            long end = Walk.ChunkEnd(b, q, treeEnd, out _);
            if (end < 0 || end > treeEnd)
            {
                Console.WriteLine($"@{q}: chunk tag {tag} failed to size (end={end}) -- STOP");
                DumpContext(b, q, treeEnd, heads, headIdx);
                return;
            }
            q = (int)end;
        }
        Console.WriteLine($"reached q={q} treeEnd={treeEnd} objCount={objCount} trueHeaders={heads.Count} headIdx={headIdx}  {(q==treeEnd?"EXACT":"SHORT/OVER")}");
    }

    static void DumpContext(byte[] b, int at, int treeEnd, List<(int start,int afterTag24,string name)> heads, int headIdx)
    {
        Console.WriteLine($"   depth-of-search around q={at}:");
        var sb = new System.Text.StringBuilder();
        int from = Math.Max(0, at - 24), to = Math.Min(treeEnd, at + 64);
        for (int o = from; o < to; o++)
        {
            if (o == at) sb.Append("|| ");
            sb.Append(b[o].ToString("X2")).Append(' ');
        }
        Console.WriteLine("   " + sb);
        Console.WriteLine($"   next few true headers from index {headIdx}:");
        for (int i = headIdx; i < Math.Min(headIdx + 4, heads.Count); i++)
            Console.WriteLine($"     [{i}] start={heads[i].start}  name=\"{heads[i].name}\"  (delta from q: {heads[i].start - at})");
    }
}
