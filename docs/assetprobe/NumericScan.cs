// Blind numeric scan of a MonoBehaviour's own custom data (game-authored, no schema -- doc14 SS7.6/SS7.8).
// At every aligned offset, interpret bytes as double/float and report ones in a physically plausible range,
// side by side across every named instance, so a human can eyeball for a per-body-consistent pattern before
// it's cross-checked against an external oracle (05's method: statistical fit, not assumption).
static class NumericScanMode
{
    public static void ScanDoubles(string[] files, string scriptIdHex, double lo, double hi)
    {
        var target = System.Convert.FromHexString(scriptIdHex);
        var byOffset = new System.Collections.Generic.SortedDictionary<int, System.Collections.Generic.List<(string owner, double val)>>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var byPathId = pf.Objects.ToDictionary(o => o.PathId);
            // Build pathId -> owning GameObject name map once per file.
            var ownerName = new System.Collections.Generic.Dictionary<long, string>();
            foreach (var o2 in pf.Objects)
            {
                if (o2.TypeId < 0 || o2.TypeId >= pf.Types.Count || pf.Types[o2.TypeId].ClassId != 1) continue;
                long gs = pf.H.DataOffset + o2.ByteOffset;
                var g = GameObjectParser.Parse(b, gs, gs + o2.ByteSize);
                if (g.Error != null) continue;
                foreach (var c in g.Components)
                    if (c.FileId == 0) ownerName[c.PathId] = g.Name;
            }

            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                var te = pf.Types[o.TypeId];
                if (te.ClassId != 114 || te.ScriptId == null || !te.ScriptId.AsSpan().SequenceEqual(target)) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                long objEnd = objStart + o.ByteSize;
                var m = MonoBehaviourBaseParser.Parse(b, objStart, objEnd);
                if (m.Error != null) continue;
                string owner = ownerName.TryGetValue(o.PathId, out var n) ? n : $"pathId={o.PathId}";
                long customStart = m.ParseEnd;
                int customLen = (int)(objEnd - customStart);
                for (int off = 0; off + 8 <= customLen; off += 4)
                {
                    double v = BitConverter.ToDouble(b, (int)customStart + off);
                    if (double.IsFinite(v) && v >= lo && v <= hi)
                    {
                        if (!byOffset.TryGetValue(off, out var list)) byOffset[off] = list = new();
                        list.Add((owner, v));
                    }
                }
            }
        }
        foreach (var kv in byOffset)
        {
            if (kv.Value.Count < 3) continue;   // need recurrence across several instances to be interesting
            Console.WriteLine($"offset={kv.Key} hits={kv.Value.Count}");
            foreach (var (owner, val) in kv.Value.OrderBy(x => x.owner))
                Console.WriteLine($"    {owner,-14} = {val:G6}");
        }
    }

    // Magnitude-agnostic: flag offsets where every hit across a >=minHits-body group is pairwise DISTINCT
    // (the signature a genuine per-body parameter must have -- radius/mu/SOI cannot coincide between two
    // different bodies) and each value's magnitude falls in a broad "plausible physical quantity" band,
    // for both double and float32 interpretations.
    public static void FindUniquePerBody(string[] files, string scriptIdHex, int minHits)
    {
        var target = Convert.FromHexString(scriptIdHex);
        var dblByOffset = new SortedDictionary<int, List<(string owner, double val)>>();
        var fltByOffset = new SortedDictionary<int, List<(string owner, double val)>>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var ownerName = new Dictionary<long, string>();
            foreach (var o2 in pf.Objects)
            {
                if (o2.TypeId < 0 || o2.TypeId >= pf.Types.Count || pf.Types[o2.TypeId].ClassId != 1) continue;
                long gs = pf.H.DataOffset + o2.ByteOffset;
                var g = GameObjectParser.Parse(b, gs, gs + o2.ByteSize);
                if (g.Error != null) continue;
                foreach (var c in g.Components) if (c.FileId == 0) ownerName[c.PathId] = g.Name;
            }
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                var te = pf.Types[o.TypeId];
                if (te.ClassId != 114 || te.ScriptId == null || !te.ScriptId.AsSpan().SequenceEqual(target)) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                long objEnd = objStart + o.ByteSize;
                var m = MonoBehaviourBaseParser.Parse(b, objStart, objEnd);
                if (m.Error != null) continue;
                string owner = ownerName.TryGetValue(o.PathId, out var n) ? n : $"pathId={o.PathId}";
                long customStart = m.ParseEnd;
                int customLen = (int)(objEnd - customStart);
                for (int off = 0; off + 8 <= customLen; off += 4)
                {
                    double dv = BitConverter.ToDouble(b, (int)customStart + off);
                    if (Plausible(dv)) { if (!dblByOffset.TryGetValue(off, out var l)) dblByOffset[off] = l = new(); l.Add((owner, dv)); }
                }
                for (int off = 0; off + 4 <= customLen; off += 4)
                {
                    float fv = BitConverter.ToSingle(b, (int)customStart + off);
                    if (Plausible(fv)) { if (!fltByOffset.TryGetValue(off, out var l)) fltByOffset[off] = l = new(); l.Add((owner, (double)fv)); }
                }
            }
        }
        Console.WriteLine("=== double, all-distinct candidates ===");
        ReportDistinct(dblByOffset, minHits);
        Console.WriteLine("=== float32, all-distinct candidates ===");
        ReportDistinct(fltByOffset, minHits);
    }

    static bool Plausible(double v) => double.IsFinite(v) && Math.Abs(v) is > 1e-6 and < 1e30;

    static void ReportDistinct(SortedDictionary<int, List<(string owner, double val)>> byOffset, int minHits)
    {
        foreach (var kv in byOffset)
        {
            if (kv.Value.Count < minHits) continue;
            var distinctCount = kv.Value.Select(x => x.val).Distinct().Count();
            if (distinctCount != kv.Value.Count) continue;   // some two bodies share a value -> not a per-body param
            Console.WriteLine($"offset={kv.Key} hits={kv.Value.Count} (all distinct)");
            foreach (var (owner, val) in kv.Value.OrderBy(x => x.owner))
                Console.WriteLine($"    {owner,-14} = {val:G6}");
        }
    }
}
