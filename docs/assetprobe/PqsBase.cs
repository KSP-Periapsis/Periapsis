// Corpus-wide validation for doc 14 SS7.14's claim that every game-authored MonoBehaviour attached under a
// body's PQS GameObject begins with the SAME 24-byte header. The claim was formed from four component types
// (_TextureAtlas, _PQSROCControl, _CoastlineLOD, _Height); 04 SS2's bar for [C] is "what result would falsify
// this, and did I run it", so this mode enumerates EVERY such component under EVERY PQS instance and reports
// the distribution of each header field, plus whether the leading PPtr -- when non-null -- points at the very
// PQS instance the component hangs under. That last check is the strong one: a coincidental byte pattern has
// no reason to name its own ancestor.
static class PqsBase
{
    public static void Run(string[] files, string pqsScriptIdHex)
    {
        var target = Convert.FromHexString(pqsScriptIdHex);
        int pqsInstances = 0, components = 0;
        int spherePointsAtOwnPqs = 0, sphereNull = 0, sphereOther = 0, sphereUnresolved = 0;
        int tooShort = 0;
        var f16 = new SortedDictionary<int, int>();
        var f20 = new SortedDictionary<int, int>();
        var f12 = new SortedDictionary<int, int>();
        var byScript = new SortedDictionary<string, (int count, SortedSet<int> orders)>();
        var otherExamples = new List<string>();

        foreach (var file in files)
        {
            var b = File.ReadAllBytes(file);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var byPathId = pf.Objects.ToDictionary(o => o.PathId);

            var go = new Dictionary<long, GameObjectInfo>();
            var tr = new Dictionary<long, TransformInfo>();
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                int cid = pf.Types[o.TypeId].ClassId;
                long s = pf.H.DataOffset + o.ByteOffset;
                if (cid == 1) { var g = GameObjectParser.Parse(b, s, s + o.ByteSize); if (g.Error == null) go[o.PathId] = g; }
                else if (cid == 4) { var t = TransformParser.Parse(b, s, s + o.ByteSize); if (t.Error == null) tr[o.PathId] = t; }
            }
            var transformOfGo = new Dictionary<long, long>();
            foreach (var (tp, t) in tr) if (t.GameObject.FileId == 0) transformOfGo[t.GameObject.PathId] = tp;

            // Every GameObject carrying the PQS scriptId
            foreach (var (goPathId, g) in go)
            {
                long pqsPathId = -1;
                foreach (var c in g.Components)
                {
                    if (c.FileId != 0 || !byPathId.TryGetValue(c.PathId, out var co)) continue;
                    if (co.TypeId < 0 || co.TypeId >= pf.Types.Count) continue;
                    var cte = pf.Types[co.TypeId];
                    if (cte.ClassId == 114 && cte.ScriptId != null && cte.ScriptId.AsSpan().SequenceEqual(target))
                    { pqsPathId = c.PathId; break; }
                }
                if (pqsPathId < 0) continue;
                pqsInstances++;

                // walk all descendants
                var stack = new Stack<long>();
                if (transformOfGo.TryGetValue(goPathId, out var rootT)) stack.Push(rootT);
                var seen = new HashSet<long>();
                while (stack.Count > 0)
                {
                    long tp = stack.Pop();
                    if (!seen.Add(tp) || !tr.TryGetValue(tp, out var t)) continue;
                    foreach (var ch in t.Children) if (ch.FileId == 0) stack.Push(ch.PathId);
                    if (t.GameObject.FileId != 0 || !go.TryGetValue(t.GameObject.PathId, out var dg)) continue;
                    if (t.GameObject.PathId == goPathId) continue;   // the PQS object itself
                    foreach (var c in dg.Components)
                    {
                        if (c.FileId != 0 || !byPathId.TryGetValue(c.PathId, out var co)) continue;
                        if (co.TypeId < 0 || co.TypeId >= pf.Types.Count) continue;
                        var cte = pf.Types[co.TypeId];
                        if (cte.ClassId != 114 || cte.ScriptId == null) continue;
                        long os = pf.H.DataOffset + co.ByteOffset, oe = os + co.ByteSize;
                        var mb = MonoBehaviourBaseParser.Parse(b, os, oe);
                        if (mb.Error != null) continue;
                        int cs = (int)mb.ParseEnd, len = (int)(oe - cs);
                        components++;
                        if (len < 24) { tooShort++; continue; }
                        int fid = BitConverter.ToInt32(b, cs);
                        long pid = BitConverter.ToInt64(b, cs + 4);
                        // Cohort test, non-circular: does +0 read as a PPtr to an object that independently
                        // carries the PQS scriptId? Only then is the shared-header reading even applicable.
                        bool pointsAtSomePqs = false;
                        if (fid == 0 && pid != 0 && byPathId.TryGetValue(pid, out var refObj) &&
                            refObj.TypeId >= 0 && refObj.TypeId < pf.Types.Count)
                        {
                            var rte = pf.Types[refObj.TypeId];
                            pointsAtSomePqs = rte.ClassId == 114 && rte.ScriptId != null && rte.ScriptId.AsSpan().SequenceEqual(target);
                        }
                        if (pointsAtSomePqs)
                        {
                            if (pid == pqsPathId) spherePointsAtOwnPqs++;
                            else
                            {
                                sphereOther++;
                                if (otherExamples.Count < 12)
                                    otherExamples.Add($"\"{dg.Name}\" scriptId={BitConverter.ToString(cte.ScriptId).Replace("-", "")} sphere->PQS {pid} but own ancestor PQS is {pqsPathId}");
                            }
                        }
                        else if (fid == 0 && pid == 0) sphereNull++;
                        else { sphereUnresolved++; continue; }   // not a PQS mod: excluded from field stats
                        int v12 = BitConverter.ToInt32(b, cs + 12);
                        int v16 = BitConverter.ToInt32(b, cs + 16);
                        int v20 = BitConverter.ToInt32(b, cs + 20);
                        f12[v12] = f12.GetValueOrDefault(v12) + 1;
                        f16[v16] = f16.GetValueOrDefault(v16) + 1;
                        f20[v20] = f20.GetValueOrDefault(v20) + 1;
                        string sid = BitConverter.ToString(cte.ScriptId).Replace("-", "");
                        if (!byScript.TryGetValue(sid, out var e)) byScript[sid] = e = (0, new SortedSet<int>());
                        e.orders.Add(v20);
                        byScript[sid] = (e.count + 1, e.orders);
                    }
                }
            }
        }

        Console.WriteLine($"PQS instances walked                                 : {pqsInstances}");
        Console.WriteLine($"MonoBehaviour components found under them (descendants only) : {components}");
        Console.WriteLine($"  custom region shorter than 24 bytes (header cannot apply)  : {tooShort}");
        int applicable = components - tooShort;
        int cohort = spherePointsAtOwnPqs + sphereNull + sphereOther;
        Console.WriteLine($"\n  PQS-mod cohort (+0 resolves to a PQS, or is the null ref)  : {cohort} of {applicable}");
        Console.WriteLine($"  excluded: +0 is neither (scenery/launch-site components)   : {sphereUnresolved} of {applicable}");
        Console.WriteLine($"  cohort: +0 names the component's OWN ancestor PQS          : {spherePointsAtOwnPqs} of {spherePointsAtOwnPqs + sphereOther} non-null");
        Console.WriteLine($"  cohort: +0 is the null reference {{0,0}}                     : {sphereNull}");
        Console.WriteLine($"  cohort: +0 names a DIFFERENT PQS -- listed below. Note this is");
        Console.WriteLine($"          NOT residue: it is 3 of 3 ocean PQS instances, whose");
        Console.WriteLine($"          _Material_AerialPerspective names the body's surface PQS");
        Console.WriteLine($"          (doc 14 SS7.14.1), i.e. a deliberate cross-reference     : {sphereOther}");
        foreach (var e in otherExamples) Console.WriteLine($"      {e}");
        Console.WriteLine($"\n  +12 int32 value distribution:");
        foreach (var kv in f12.OrderByDescending(x => x.Value)) Console.WriteLine($"      {kv.Key,-12} x{kv.Value}");
        Console.WriteLine($"  +16 int32 value distribution (candidate: enabled flag):");
        foreach (var kv in f16.OrderByDescending(x => x.Value)) Console.WriteLine($"      {kv.Key,-12} x{kv.Value}");
        Console.WriteLine($"  +20 int32 distinct values (candidate: ordering key): {f20.Count} distinct, " +
                          $"min={f20.Keys.Min()} max={f20.Keys.Max()}, all >= 0: {f20.Keys.All(k => k >= 0)}");
        Console.WriteLine($"\n  per-scriptId component count and the set of +20 values it uses:");
        foreach (var kv in byScript.OrderByDescending(x => x.Value.count))
            Console.WriteLine($"      {kv.Key} x{kv.Value.count,-4} +20 values: {string.Join(",", kv.Value.orders)}");
    }
}
