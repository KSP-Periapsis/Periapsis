// Byte-diff same-size instances of a scriptId's custom data region to separate constant/structural bytes
// from per-body-varying fields -- pure corpus statistics (05's method), no schema assumed.
static class ByteDiffMode
{
    public static void DiffCustomData(string[] files, string scriptIdHex)
    {
        var target = System.Convert.FromHexString(scriptIdHex);
        var bySize = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<(string label, byte[] data)>>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                var te = pf.Types[o.TypeId];
                if (te.ClassId != 114 || te.ScriptId == null || !te.ScriptId.AsSpan().SequenceEqual(target)) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                long objEnd = objStart + o.ByteSize;
                var m = MonoBehaviourBaseParser.Parse(b, objStart, objEnd);
                if (m.Error != null) continue;
                int customLen = (int)(objEnd - m.ParseEnd);
                var data = new byte[customLen];
                System.Array.Copy(b, (int)m.ParseEnd, data, 0, customLen);
                if (!bySize.TryGetValue(customLen, out var list)) bySize[customLen] = list = new();
                list.Add(($"{Path.GetFileName(f)}:pathId={o.PathId}", data));
            }
        }

        foreach (var kv in bySize.OrderByDescending(x => x.Value.Count))
        {
            var group = kv.Value;
            Console.WriteLine($"=== customLen={kv.Key} instances={group.Count} ({string.Join(", ", group.Select(g => g.label))}) ===");
            if (group.Count < 2) { Console.WriteLine("  (only one instance, nothing to diff)"); continue; }

            var runs = new List<(int start, int len, bool varies)>();
            int runStart = 0; bool? runVaries = null;
            for (int off = 0; off < kv.Key; off++)
            {
                byte first = group[0].data[off];
                bool varies = false;
                for (int i = 1; i < group.Count; i++) { if (group[i].data[off] != first) { varies = true; break; } }
                if (runVaries == null) { runVaries = varies; runStart = off; }
                else if (varies != runVaries.Value)
                {
                    runs.Add((runStart, off - runStart, runVaries.Value));
                    runStart = off; runVaries = varies;
                }
            }
            if (runVaries != null) runs.Add((runStart, kv.Key - runStart, runVaries.Value));

            foreach (var r in runs)
                Console.WriteLine($"  [{r.start,5}..{r.start + r.len - 1,5}] len={r.len,-5} {(r.varies ? "VARIES" : "constant")}");
        }
    }
}
