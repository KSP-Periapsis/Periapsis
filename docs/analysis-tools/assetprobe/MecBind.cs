// mecbind <file>: doc 30. Every non-legacy AnimationClip in one file, matched to the Animator-carrying node
// whose hierarchy it animates. Oracle: a non-legacy clip's GenericBinding.path is hypothesised to be the CRC-32
// (IEEE, reflected 0xEDB88320) of the bound node's '/'-separated path relative to the Animator's node. That
// hypothesis is falsifiable: random 32-bit values would essentially never land in a ~200-entry hash set, so a
// clip whose bindings resolve 100% against one hierarchy confirms both the hash and the owning figure.
//
// Animator (classId 95) is only used here for its m_GameObject PPtr (first 12 bytes, as for every Component).
static class MecBindMode
{
    static readonly uint[] Table = Enumerable.Range(0, 256).Select(i =>
    {
        uint c = (uint)i;
        for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    public static uint Crc(string s)
    {
        uint c = 0xFFFFFFFFu;
        foreach (char ch in s) c = Table[(c ^ (byte)ch) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }

    public static void Run(string[] files, string which, bool verbose)
    {
        var f = files.First(x => Path.GetFileName(x).Equals(which, StringComparison.OrdinalIgnoreCase));
        var m = KscProbe.Load(f)!;
        long D = m.PF.H.DataOffset;
        string NameOfTr(long tr) => m.Tr.TryGetValue(tr, out var t) && m.Go.TryGetValue(t.GameObject.PathId, out var g) ? g.Name : "?";

        // every Animator's hierarchy, as a hash -> path map
        var bases = new List<(long go, string label, Dictionary<uint, string> hashes)>();
        foreach (var o in m.PF.Objects)
        {
            if (o.TypeId < 0 || m.PF.Types[o.TypeId].ClassId != 95) continue;
            long s = D + o.ByteOffset;
            long goPid = BitConverter.ToInt64(m.B, (int)s + 4);
            if (!m.TrOfGo.TryGetValue(goPid, out var tr)) continue;
            var h = new Dictionary<uint, string>();
            void Walk(long t, string p)
            {
                h[Crc(p)] = p;
                if (!m.Tr.TryGetValue(t, out var ti)) return;
                foreach (var c in ti.Children) if (c.FileId == 0) Walk(c.PathId, p.Length == 0 ? NameOfTr(c.PathId) : p + "/" + NameOfTr(c.PathId));
            }
            Walk(tr, "");
            string root = CrewFigure.RootName(m, goPid, out var rp);
            bases.Add((goPid, $"{m.Go[goPid].Name}@{root}({rp})", h));
        }
        Console.WriteLine($"Animator components in {which}: {bases.Count}");
        // Fallback bases for clips no Animator hierarchy explains: every node of every prefab root, as a base.
        var allBases = new List<(string label, HashSet<uint> hashes)>();
        foreach (var (tp, t) in m.Tr)
        {
            var hs = new HashSet<uint>();
            void W2(long x, string p)
            {
                hs.Add(Crc(p));
                if (!m.Tr.TryGetValue(x, out var xi)) return;
                foreach (var c in xi.Children) if (c.FileId == 0) W2(c.PathId, p.Length == 0 ? NameOfTr(c.PathId) : p + "/" + NameOfTr(c.PathId));
            }
            if (t.Children.Count == 0) continue;
            W2(tp, "");
            string rn = CrewFigure.RootName(m, t.GameObject.PathId, out var rpid);
            allBases.Add(($"{NameOfTr(tp)}@{rn}({rpid})", hs));
        }

        int clips = 0, full = 0;
        var tuple = new Dictionary<string, int>();
        foreach (var o in m.PF.Objects)
        {
            if (o.TypeId < 0 || m.PF.Types[o.TypeId].ClassId != 74) continue;
            long s = D + o.ByteOffset;
            var ci = ClipParser.Parse(m.B, s, s + o.ByteSize);
            if (ci.Legacy != 0) continue;
            clips++;
            var tb = ci.Binds.Where(b => b.typeId == 4).ToList();
            foreach (var b in ci.Binds) { var k = $"type={b.typeId} custom={b.custom} attr={b.attr} pptr={b.isPPtr}"; tuple[k] = tuple.TryGetValue(k, out var v) ? v + 1 : 1; }
            var best = bases.Select(bs => (bs, n: ci.Binds.Count(b => bs.hashes.ContainsKey(b.path)))).OrderByDescending(x => x.n).FirstOrDefault();
            int bn = best.bs.label == null ? 0 : best.n;
            if (bn == ci.Binds.Count) full++;
            var ownerList = bases.Where(bs => ci.Binds.All(b => bs.hashes.ContainsKey(b.path))).Select(bs => bs.label.Split('@')[1].Split('(')[0]).Distinct().OrderBy(x => x).ToList();
            int owners = ownerList.Count;
            var paths = best.bs.label == null ? new List<string>() : ci.Binds.Where(b => best.bs.hashes.ContainsKey(b.path)).Select(b => best.bs.hashes[b.path]).Distinct().ToList();
            Console.WriteLine($"clip pid={o.PathId} \"{ci.Name}\" {(ci.Error == null ? "exact" : "ERR " + ci.Error)} rate={ci.SampleRate} wrap={ci.WrapMode} start={ci.StartTime:0.####} stop={ci.StopTime:0.####} len={ci.StopTime - ci.StartTime:0.####} loopTime={ci.LoopTime} " +
                $"binds={ci.Binds.Count} resolved={bn} nodes={paths.Count} fullyResolvingAnimators={owners} owners=[{string.Join(",", ownerList)}] streamed={ci.StreamedWords} dense={ci.DenseFrames} const={ci.ConstCount}");
            if (bn == 0 && ci.Binds.Count > 0)
            {
                var fb = allBases.Select(x => (x.label, n: ci.Binds.Count(b => x.hashes.Contains(b.path)))).OrderByDescending(x => x.n).First();
                Console.WriteLine($"      fallback best base in this file: \"{fb.label}\" resolves {fb.n}/{ci.Binds.Count}");
            }
            if (verbose) foreach (var p in paths.OrderBy(x => x, StringComparer.Ordinal)) Console.WriteLine($"      {p}");
        }
        Console.WriteLine($"\nnon-legacy clips: {clips}, every binding resolved against one Animator hierarchy: {full}");
        foreach (var (k, v) in tuple.OrderByDescending(x => x.Value)) Console.WriteLine($"  binding {k}: {v}");
    }
}
