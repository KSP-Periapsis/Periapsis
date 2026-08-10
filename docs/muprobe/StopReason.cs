// For every "short" file under the baseline rule (stop-on-unrecognized-tag), classify why
// it stopped: did it hit a genuinely unrecognized tag value (a real termination-rule gap),
// or did it hit a *recognized* tag whose payload failed to size (one of the already-known
// ~20 chunk edge cases), which would cascade into a false "short" reading regardless of
// how good the termination rule is?
static class StopReason
{
    static readonly HashSet<uint> KnownTags = new(){0,1,2,7,8,9,10,12,22,23,24,25,26,27,28,29,30,31,32};

    static long Obj(byte[] b, int p, int limit, ref int objects, out string reason, out uint reasonTag)
    {
        reason = ""; reasonTag = 0;
        int q = p;
        if (T2Parse.StrictStr(b, ref q, limit) == null) { reason = "name-parse-fail"; return -1; }
        if (q + 40 > limit) { reason = "transform-oob"; return -1; }
        q += 40;
        objects++;
        Walk.LastVertexCount = 0;
        while (true)
        {
            if (q + 4 > limit) return q;
            uint tag = BitConverter.ToUInt32(b, q);
            if (!KnownTags.Contains(tag)) { reason = "unrecognized-tag"; reasonTag = tag; return q; }
            if (tag == 0)
            {
                long child = Obj(b, q + 4, limit, ref objects, out string r2, out uint rt2);
                if (child < 0) { reason = r2; reasonTag = rt2; return -1; }
                if (r2 != "") { reason = r2; reasonTag = rt2; return q; }  // child stopped short -> propagate as OUR stop point
                q = (int)child; continue;
            }
            long end = Walk.ChunkEnd(b, q, limit, out uint sizedTag);
            if (end < 0) { reason = $"chunk-size-fail"; reasonTag = tag; return q; }
            if (end > limit) { reason = "chunk-overshoot"; reasonTag = tag; return q; }
            q = (int)end;
        }
    }

    public static void Run(string[] files)
    {
        var reasonCounts = new Dictionary<string,int>();
        var reasonTagCounts = new Dictionary<string,int>();
        var examplesByTag = new Dictionary<uint,List<string>>();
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
            if (reason == "unrecognized-tag")
            {
                reasonTagCounts[rtag.ToString()] = reasonTagCounts.TryGetValue(rtag.ToString(), out var c2) ? c2 + 1 : 1;
                if (!examplesByTag.TryGetValue(rtag, out var lst)) examplesByTag[rtag] = lst = new();
                if (lst.Count < 3) lst.Add(f);
            }
        }
        Console.WriteLine($"exact={exactCount}  short={shortCount}  hardFail={hardFail}\n");
        Console.WriteLine("why each short file's root-level parse actually stopped:");
        foreach (var kv in reasonCounts.OrderByDescending(x => x.Value))
            Console.WriteLine($"   {kv.Key,-28} x{kv.Value}");
        Console.WriteLine("\nactual unrecognized tag VALUES seen at the stop point (as hex / float / ascii):");
        foreach (var kv in reasonTagCounts.OrderByDescending(x => x.Value).Take(15))
        {
            uint v = uint.Parse(kv.Key);
            float fv = BitConverter.Int32BitsToSingle(unchecked((int)v));
            var bytes = BitConverter.GetBytes(v);
            string ascii = string.Concat(bytes.Select(bb => bb >= 0x20 && bb <= 0x7E ? ((char)bb).ToString() : "."));
            Console.WriteLine($"   {v,12} = 0x{v:X8} = {fv,14:0.###} = \"{ascii}\"   x{kv.Value}   e.g. {(examplesByTag.TryGetValue(v, out var ex) ? Path.GetFileName(ex[0]) : "")}");
        }
    }
}
