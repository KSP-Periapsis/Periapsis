// Classify why each remaining "short" file under the nakedhead rule actually stops:
// a known chunk-sizing edge case (pre-existing, cataloged in doc 02 §8.8/§10) vs a
// genuinely new termination gap (neither a known tag, nor a valid header per Header.Try).
static class NakedStopReason
{
    static readonly HashSet<uint> KnownTags = new(){0,1,2,7,8,9,10,12,22,23,24,25,26,27,28,29,30,31,32};

    static long Obj(byte[] b, int p, int limit, ref int objects, out string reason, out uint reasonTag)
    {
        reason = ""; reasonTag = 0;
        if (!Header.TryLoose(b, p, limit, out int q)) { reason = "header-parse-fail"; return -1; }
        objects++;
        while (true)
        {
            if (q + 4 > limit) return q;
            uint tag = BitConverter.ToUInt32(b, q);
            if (tag == 0)
            {
                long child = Obj(b, q + 4, limit, ref objects, out string r2, out uint rt2);
                if (child < 0) { reason = r2; reasonTag = rt2; return q; }
                q = (int)child; continue;
            }
            if (KnownTags.Contains(tag))
            {
                long end = Walk.ChunkEnd(b, q, limit, out _);
                if (end < 0) { reason = "chunk-size-fail"; reasonTag = tag; return q; }
                if (end > limit) { reason = "chunk-overshoot"; reasonTag = tag; return q; }
                q = (int)end; continue;
            }
            if (Header.Try(b, q, limit, out _))
            {
                long child = Obj(b, q, limit, ref objects, out string r3, out uint rt3);
                if (child < 0) { reason = r3; reasonTag = rt3; return q; }
                q = (int)child; continue;
            }
            reason = "unrecognized-tag"; reasonTag = tag; return q;
        }
    }

    public static void Run(string[] files)
    {
        var reasonCounts = new Dictionary<string,int>();
        var examples = new Dictionary<string,List<string>>();
        int shortCount = 0, exactCount = 0, hardFail = 0;
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            int treeEnd = Anchor.ObjectTreeEnd(b);
            int rootAt = 8;
            if (T2Parse.StrictStr(b, ref rootAt, treeEnd) == null) { hardFail++; continue; }
            int objs = 0;
            long got = Obj(b, rootAt, treeEnd, ref objs, out string reason, out uint rtag);
            if (got < 0) { hardFail++; continue; }
            if (got == treeEnd) { exactCount++; continue; }
            shortCount++;
            string key = reason == "chunk-size-fail" || reason == "chunk-overshoot" ? $"{reason}:tag{rtag}" : reason;
            reasonCounts[key] = reasonCounts.TryGetValue(key, out var c) ? c + 1 : 1;
            if (!examples.TryGetValue(key, out var lst)) examples[key] = lst = new();
            if (lst.Count < 6) lst.Add(f);
        }
        Console.WriteLine($"exact={exactCount}  short={shortCount}  hardFail={hardFail}\n");
        Console.WriteLine("why each remaining short file stops:");
        foreach (var kv in reasonCounts.OrderByDescending(x => x.Value))
        {
            Console.WriteLine($"   {kv.Key,-28} x{kv.Value}");
            foreach (var e in examples[kv.Key]) Console.WriteLine($"       {e}");
        }
    }
}
