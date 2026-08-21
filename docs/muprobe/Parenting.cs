// The parent/child attachment question of doc 02 SS10 item 2, scored against oracles that
// byte consumption cannot see.
//
// Background. Byte consumption is invariant under re-parenting: whether object B is read as
// a child of A or as a sibling of A, the same bytes are consumed in the same order, so the
// 701/702 byte-exact figure cannot choose between attachment rules (doc 02 SS8.9, doc 18
// SS10.6). Two candidate mechanisms are implemented here and scored:
//
//   rule A (the published greedy rule)  every newly-read object becomes a child of whichever
//                                       object currently holds the parse cursor.
//   rule P (tag 1 = end of object)      a tag-1 chunk terminates the current object's chunk
//                                       list; the reader consumes it and returns to the
//                                       caller. Tag 0 still introduces a child. A run of N
//                                       tag-1 words therefore pops N levels, which needs no
//                                       special case -- each caller sees the next one itself.
//
// Plus two payload corrections that only show up here, because both are byte-neutral --
// each was sized as a DISTANCE to the next independently-located object header, so each
// silently absorbed the marker word that follows it:
//   t2fix    doc 02 SS8.10 reads the tag-2 trailer as `string; uint32; byte`. Measured by
//            `t2trail`, it is `string; byte` -- the "uint32" is the following chunk tag word.
//            149 of the 157 naked continuations.
//   tag8fix  doc 02 SS8.8.1 sizes the zero-material tag-8 renderer at 16 bytes on a
//            "constant 6-byte tail 00 00 01 00 00 00". It is 12 bytes with a 2-byte tail;
//            the last four bytes are the next chunk tag (`1` in the files SS8.8.1 examined,
//            `0` in ladderTelescopic/model.mu, so not constant). The other 8.
// With both, naked continuations across the whole corpus go to ZERO and byte-exactness is
// unchanged at 701/702 -- which is the falsification test for each.
//
// Oracles:
//   1. balance  -- under rule P every non-root object must be closed by exactly one tag-1,
//                  so tag1Count == objects - 1, no pop past the root, and the walk must end
//                  with the cursor back at the root. Rule A cannot fail this test because it
//                  does not make the prediction; rule P can, which is the point.
//   2. anim     -- animation target paths (doc 02 SS8.10) are hierarchy-relative, so each
//                  '/'-separated segment should name an immediate child of the previous one,
//                  and the first segment an immediate child of the object carrying the
//                  animation. Scored four ways: anchored/unanchored x immediate/descendant,
//                  the unanchored pair being the published 14.8% / 99.6% figures.
//   3. series   -- objects named with an incrementing numeric suffix on a shared stem
//                  (`Col1`, `Col2`, ...) are authored as a set. Counts how often member k is
//                  a sibling of member k-1 rather than its child.
//   4. layer    -- Unity layer (tag 24) agreement across parent->child edges vs across
//                  sibling pairs.
//
// Usage: parenting [A|P|both]   (default both)
static class Parenting
{
    static readonly HashSet<uint> KnownTags = new(){0,1,2,7,8,9,10,12,22,23,24,25,26,27,28,29,30,31,32};

    public sealed class Obj
    {
        public string Name = "";
        public float[] T = new float[10];        // local pos x3, rot x,y,z,w, scale x3
        public float[] Comp = new float[4];      // composed rotation, root down
        public float[] CPos = new float[3];      // composed position, root down
        public int Parent = -1;
        public int Depth;
        public int At;
        public uint Layer = uint.MaxValue;
        public bool Naked;
        public bool Extra;                       // the 11th (extra trailing) transform float was present
        public float ExtraVal;
        public HashSet<uint> Tags = new();       // chunk tags seen in this object's own chunk list
        public List<int> Kids = new();
    }

    public sealed class Tree
    {
        public List<Obj> Objs = new();
        public List<(int owner, string path)> Paths = new();
        public int Tag1 = 0, PopPastRoot = 0, Naked = 0, EndDepth = -1;   // EndDepth: depth of the FIRST loop to run out of stream = deepest object still open
        public long Got = -1;
        public bool Exact;
        public List<string> NakedWhere = new();
    }

    // ---- tag 2 with target-path capture, and the trailer length as a parameter ----------
    static long T2End(byte[] b, int start, int limit, int trailBytes, int owner, Tree t)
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
                var path = T2Parse.StrictStr(b, ref p, limit); if (path == null) return -1;
                if (T2Parse.StrictStr(b, ref p, limit) == null) return -1;
                if (p + 16 > limit) return -1;
                p += 12;
                uint keys = BitConverter.ToUInt32(b, p); p += 4;
                if (keys > 200000) return -1;
                long need = (long)keys * 20;
                if (p + need > limit) return -1;
                p += (int)need;
                if (path.Length > 0 && t != null) t.Paths.Add((owner, path));
            }
        }
        if (T2Parse.StrictStr(b, ref p, limit) == null) return -1;
        if (p + trailBytes > limit) return -1;
        return p + trailBytes;
    }

    static long ChunkEnd(byte[] b, int p, int e, ref uint lastVc, int trail, bool tag8fix, int owner, Tree t)
    {
        uint tag = BitConverter.ToUInt32(b, p);
        if (tag == 2) return T2End(b, p, e, trail, owner, t);
        // The second byte-neutral sizing correction, found the same way as t2fix. Doc 02
        // SS8.8.1 sizes the zero-material renderer variant at 16 bytes, on a "constant
        // 6-byte tail 00 00 01 00 00 00". Measured here, the tail is 2 bytes and the last
        // four are the NEXT chunk tag word -- `01 00 00 00` (tag 1) in the files SS8.8.1
        // examined, but `00 00 00 00` (tag 0, a child marker) in ladderTelescopic/model.mu,
        // so it is not constant. Consumption is identical; a swallowed marker is not.
        if (tag8fix && tag == 8 && p + 12 <= e && b[p + 6] == 0) return p + 12;
        return Xform.ChunkEnd(b, p, e, ref lastVc);
    }

    // ---- the walk ----------------------------------------------------------------------
    // popped: this object's chunk list was closed by a tag-1 word (rule P only).
    static long Walk(byte[] b, int p, int limit, int depth, int parent, bool naked,
                     Tree t, bool pop, int trail, bool tag8fix, out bool popped)
    {
        popped = false;
        if (!Header.TryLoose(b, p, limit, out int q)) return -1;
        int np = p;
        string name = T2Parse.StrictStr(b, ref np, limit) ?? "";
        int self = t.Objs.Count;
        var n = new Obj { Name = name, Parent = parent, Depth = depth, At = p, Naked = naked };
        for (int i = 0; i < 10; i++) n.T[i] = BitConverter.ToSingle(b, np + i * 4);
        if (q == np + 44) { n.Extra = true; n.ExtraVal = BitConverter.ToSingle(b, np + 40); }
        t.Objs.Add(n);
        if (parent >= 0) t.Objs[parent].Kids.Add(self);
        if (naked) { t.Naked++; t.NakedWhere.Add(name); }
        uint lastVc = 0;
        while (true)
        {
            if (q + 4 > limit) { if (t.EndDepth < 0) t.EndDepth = depth; return q; }
            uint tag = BitConverter.ToUInt32(b, q);
            if (tag == 0)
            {
                long c = Walk(b, q + 4, limit, depth + 1, self, false, t, pop, trail, tag8fix, out _);
                if (c < 0) return q;
                q = (int)c; continue;
            }
            if (tag == 1)
            {
                t.Tag1++;
                if (pop)
                {
                    if (depth == 0) { t.PopPastRoot++; q += 4; continue; }   // measured, not fatal
                    popped = true; return q + 4;
                }
                q += 4; continue;
            }
            if (KnownTags.Contains(tag))
            {
                n.Tags.Add(tag);
                if (tag == 24)
                {
                    int r = q + 4;
                    if (T2Parse.StrictStr(b, ref r, limit) != null && r + 4 <= limit)
                        n.Layer = BitConverter.ToUInt32(b, r);
                }
                long end = ChunkEnd(b, q, limit, ref lastVc, trail, tag8fix, self, t);
                if (end < 0 || end > limit) return q;
                q = (int)end; continue;
            }
            if (Header.Try(b, q, limit, out _))
            {
                long c = Walk(b, q, limit, depth + 1, self, true, t, pop, trail, tag8fix, out _);
                if (c < 0) return q;
                q = (int)c; continue;
            }
            return q;
        }
    }

    public static Tree Parse(byte[] b, bool pop, int trail, bool tag8fix = true)
    {
        var t = new Tree();
        int treeEnd = Anchor.ObjectTreeEnd(b);
        int rootAt = 8;
        if (T2Parse.StrictStr(b, ref rootAt, treeEnd) == null) return t;
        t.Got = Walk(b, rootAt, treeEnd, 0, -1, false, t, pop, trail, tag8fix, out _);
        t.Exact = t.Got == treeEnd;
        foreach (var o in t.Objs)
        {
            var local = new[] { o.T[3], o.T[4], o.T[5], o.T[6] };
            if (o.Parent < 0) { o.Comp = local; o.CPos = new[] { o.T[0], o.T[1], o.T[2] }; continue; }
            var pa = t.Objs[o.Parent];
            o.Comp = Xform.QMul(pa.Comp, local);
            var scaled = new[] { o.T[0] * pa.T[7], o.T[1] * pa.T[8], o.T[2] * pa.T[9] };
            var rot = Xform.QRot(pa.Comp, scaled);
            o.CPos = new[] { pa.CPos[0] + rot[0], pa.CPos[1] + rot[1], pa.CPos[2] + rot[2] };
        }
        return t;
    }

    // ---- oracle 2: animation target paths ----------------------------------------------
    // Immediate: every segment names a direct child of the previous resolution point.
    // Descendant: every segment names some descendant of it.
    static bool ResolveImmediate(Tree t, int from, string[] seg, int i)
    {
        if (i == seg.Length) return true;
        // from < 0 means "unanchored": the first segment may name ANY object in the tree,
        // which is the looser reading the published 14.8% / 99.6% figures were computed under.
        var cand = from < 0 ? Enumerable.Range(0, t.Objs.Count) : t.Objs[from].Kids.AsEnumerable();
        foreach (int k in cand)
            if (t.Objs[k].Name == seg[i] && ResolveImmediate(t, k, seg, i + 1)) return true;
        return false;
    }

    static void Descendants(Tree t, int from, List<int> into)
    {
        if (from < 0) { for (int k = 0; k < t.Objs.Count; k++) into.Add(k); return; }   // unanchored
        foreach (int k in t.Objs[from].Kids) { into.Add(k); Descendants(t, k, into); }
    }

    static bool ResolveDescendant(Tree t, int from, string[] seg, int i)
    {
        if (i == seg.Length) return true;
        var d = new List<int>(); Descendants(t, from, d);
        foreach (int k in d)
            if (t.Objs[k].Name == seg[i] && ResolveDescendant(t, k, seg, i + 1)) return true;
        return false;
    }

    sealed class Score
    {
        public int Files, Exact, Objs, Naked, BalanceOk, PopPastRoot;
        public int PathsMulti, AnchImm, AnchDesc, FreeImm, FreeDesc;
        public int PathsNamed, NamedImm, NamedDesc;   // restricted to paths all of whose segments name an object that exists in the file
        public int PathsDangling;
        public int SeriesPairs, SeriesSibling, SeriesChild, SeriesOther;
        public int PcEdges, PcLayerSame, SibPairs, SibLayerSame;
        public int ColliderObjs, ColliderWithKids, PureColliderObjs, PureColliderWithKids;
        public int ExtraFloats;
        // which axis is the odd one out in a non-uniform scale: control group (no extra float)
        // versus the two candidate readings of the 11-float records
        public int[] Ctl = new int[4], RdA = new int[4], RdB = new int[4];
        public List<string> NakedList = new();
        public List<string> ExtraSamples = new();
        public Dictionary<string,int> ExtraVals = new();
        public Dictionary<int,int> BalanceDelta = new();
        public int ElisionOk;                 // delta == -EndDepth, i.e. every unclosed object is one still open at end of stream
        public Dictionary<int,int> ElisionErr = new();
        public List<string> BalanceBad = new();
        public List<string> ImmBad = new();
        public int BalOkFiles, BalOkPaths, BalOkImm;

    }

    static void ScoreTree(Tree t, Score s, string name)
    {
        s.Files++; if (t.Exact) s.Exact++;
        s.Objs += t.Objs.Count; s.Naked += t.Naked;
        foreach (var w in t.NakedWhere) if (s.NakedList.Count < 20) s.NakedList.Add($"{name}: \"{w}\"");
        s.PopPastRoot += t.PopPastRoot;
        int delta = t.Tag1 - (t.Objs.Count - 1);
        s.BalanceDelta[delta] = s.BalanceDelta.TryGetValue(delta, out var bc) ? bc + 1 : 1;
        bool bal = delta == 0;
        if (bal) s.BalanceOk++;
        int eerr = delta + Math.Max(t.EndDepth, 0);
        if (eerr == 0) s.ElisionOk++;
        else s.ElisionErr[eerr] = s.ElisionErr.TryGetValue(eerr, out var ec) ? ec + 1 : 1;
        if (eerr != 0 && s.BalanceBad.Count < 200) s.BalanceBad.Add($"{name} tag1={t.Tag1} objects={t.Objs.Count} delta={delta} endDepth={t.EndDepth} residual={eerr} exact={t.Exact}");
        if (!t.Exact) return;                       // only score oracles on byte-exact files
        if (bal) s.BalOkFiles++;

        foreach (var (owner, path) in t.Paths)
        {
            var seg = path.Split('/');
            if (seg.Length < 2) continue;
            s.PathsMulti++;
            bool imm = ResolveImmediate(t, owner, seg, 0);
            bool named = seg.All(g => t.Objs.Any(o => o.Name == g));
            if (!named) s.PathsDangling++;
            if (imm) s.AnchImm++;
            else if (named && s.ImmBad.Count < 400)
                s.ImmBad.Add($"{name}  owner=\"{t.Objs[owner < 0 ? 0 : owner].Name}\"  path=\"{path}\"");
            if (named)
            {
                s.PathsNamed++;
                if (imm) s.NamedImm++;
                if (ResolveDescendant(t, owner, seg, 0)) s.NamedDesc++;
            }
            if (ResolveDescendant(t, owner, seg, 0)) s.AnchDesc++;
            if (ResolveImmediate(t, -1, seg, 0)) s.FreeImm++;
            if (ResolveDescendant(t, -1, seg, 0)) s.FreeDesc++;
            if (bal) { s.BalOkPaths++; if (imm) s.BalOkImm++; }
        }

        // oracle 3: numbered series
        var byName = new Dictionary<string, List<int>>();
        for (int i = 0; i < t.Objs.Count; i++)
        {
            var nm = t.Objs[i].Name;
            if (!byName.TryGetValue(nm, out var l)) byName[nm] = l = new();
            l.Add(i);
        }
        for (int i = 0; i < t.Objs.Count; i++)
        {
            var nm = t.Objs[i].Name;
            int d = nm.Length; while (d > 0 && char.IsDigit(nm[d - 1])) d--;
            if (d == nm.Length || d == 0) continue;                       // no numeric suffix
            var digits = nm.Substring(d);
            if (digits.Length > 4) continue;
            if (!int.TryParse(digits, out int num) || num < 2) continue;
            string prevName = nm.Substring(0, d) + (num - 1).ToString(new string('0', digits.Length));
            if (!byName.TryGetValue(prevName, out var prevs))
            {
                prevName = nm.Substring(0, d) + (num - 1).ToString();
                if (!byName.TryGetValue(prevName, out prevs)) continue;
            }
            s.SeriesPairs++;
            int me = i;
            if (prevs.Any(pv => t.Objs[pv].Parent == t.Objs[me].Parent)) s.SeriesSibling++;
            else if (prevs.Any(pv => t.Objs[me].Parent == pv)) s.SeriesChild++;
            else s.SeriesOther++;
        }

        // oracle 3b: collision primitives should be leaves in authored content
        foreach (var o in t.Objs)
        {
            bool coll = o.Tags.Contains(25) || o.Tags.Contains(23) || o.Tags.Contains(26)
                     || o.Tags.Contains(27) || o.Tags.Contains(28) || o.Tags.Contains(29);
            if (!coll) continue;
            s.ColliderObjs++; if (o.Kids.Count > 0) s.ColliderWithKids++;
            bool pure = !o.Tags.Contains(7) && !o.Tags.Contains(8) && !o.Tags.Contains(9) && !o.Tags.Contains(2);
            if (pure) { s.PureColliderObjs++; if (o.Kids.Count > 0) s.PureColliderWithKids++; }
        }

        // angle 4 control group: objects with an unambiguous 10-float transform
        foreach (var o in t.Objs)
        {
            if (o.Extra) continue;
            int c = OddAxis(o.T[7], o.T[8], o.T[9]);
            if (c >= 0) s.Ctl[c]++;
        }

        // angle 4: the extra trailing transform float (doc 02 SS8.9 point 3)
        foreach (var o in t.Objs)
            if (o.Extra)
            {
                int ca = OddAxis(o.T[7], o.T[8], o.T[9]);
                int cb = OddAxis(o.T[8], o.T[9], o.ExtraVal);
                if (ca >= 0) s.RdA[ca]++;
                if (cb >= 0) s.RdB[cb]++;
                s.ExtraFloats++;
                bool uni = o.T[7] == o.T[8] && o.T[8] == o.T[9];
                if (!uni && s.ExtraSamples.Count < 12)
                    s.ExtraSamples.Add($"{name} \"{o.Name}\" 11 floats = " + string.Join(" ",
                        Enumerable.Range(0, 10).Select(i => o.T[i].ToString("0.####", System.Globalization.CultureInfo.InvariantCulture))) +
                        " | extra " + o.ExtraVal.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture));
                string k = o.ExtraVal == o.T[7] ? (uni ? "== scale.x (scale uniform)" : "== scale.x (scale NON-uniform)")
                         : o.ExtraVal == o.T[8] ? "== scale.y only"
                         : o.ExtraVal == o.T[9] ? "== scale.z only"
                         : o.ExtraVal == 1.0f ? "1.0, not any scale component"
                         : $"other: {o.ExtraVal.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}";
                s.ExtraVals[k] = s.ExtraVals.TryGetValue(k, out var xc) ? xc + 1 : 1;
            }

        // oracle 4: layer agreement, parent->child edges vs sibling pairs
        for (int i = 0; i < t.Objs.Count; i++)
        {
            var o = t.Objs[i];
            if (o.Parent >= 0 && o.Layer != uint.MaxValue && t.Objs[o.Parent].Layer != uint.MaxValue)
            { s.PcEdges++; if (o.Layer == t.Objs[o.Parent].Layer) s.PcLayerSame++; }
            for (int a = 0; a < o.Kids.Count; a++)
                for (int c = a + 1; c < o.Kids.Count; c++)
                {
                    var x = t.Objs[o.Kids[a]]; var y = t.Objs[o.Kids[c]];
                    if (x.Layer == uint.MaxValue || y.Layer == uint.MaxValue) continue;
                    s.SibPairs++; if (x.Layer == y.Layer) s.SibLayerSame++;
                }
        }
    }

    // -1 = uniform or all three different; else 0/1/2 = the index of the component that
    // differs from the other two (an authored squash along one axis).
    static int OddAxis(float x, float y, float z)
    {
        if (x == y && y == z) return -1;
        if (y == z) return 0;
        if (x == z) return 1;
        if (x == y) return 2;
        return 3;
    }

    static void Report(string label, Score s)
    {
        Console.WriteLine($"--- {label}");
        Console.WriteLine($"    files={s.Files}  byteExact={s.Exact}  objects={s.Objs}  nakedContinuations={s.Naked}");
        Console.WriteLine($"    tag1Count == objects-1 (pop balance): {s.BalanceOk} of {s.Files} files    popPastRoot events={s.PopPastRoot}");
        Console.WriteLine($"    anim paths with '/' (byte-exact files only): {s.PathsMulti}");
        Console.WriteLine($"      anchored at the animated object, immediate child : {s.AnchImm}  ({Pct(s.AnchImm, s.PathsMulti)})");
        Console.WriteLine($"      anchored at the animated object, any descendant  : {s.AnchDesc}  ({Pct(s.AnchDesc, s.PathsMulti)})");
        Console.WriteLine($"      unanchored, immediate child (published 14.8%)    : {s.FreeImm}  ({Pct(s.FreeImm, s.PathsMulti)})");
        Console.WriteLine($"      unanchored, any descendant  (published 99.6%)    : {s.FreeDesc}  ({Pct(s.FreeDesc, s.PathsMulti)})");
        Console.WriteLine($"      of those, {s.PathsDangling} name a segment no object in the file carries (unresolvable under any rule)");
        Console.WriteLine($"      excluding those: immediate child {s.NamedImm}/{s.PathsNamed} ({Pct(s.NamedImm, s.PathsNamed)})   " +
                          $"any descendant {s.NamedDesc}/{s.PathsNamed} ({Pct(s.NamedDesc, s.PathsNamed)})");
        Console.WriteLine($"    numbered-name series pairs: {s.SeriesPairs}   sibling={s.SeriesSibling} ({Pct(s.SeriesSibling, s.SeriesPairs)})  " +
                          $"child-of-predecessor={s.SeriesChild} ({Pct(s.SeriesChild, s.SeriesPairs)})  elsewhere={s.SeriesOther}");
        Console.WriteLine($"    layer agreement: parent->child {s.PcLayerSame}/{s.PcEdges} ({Pct(s.PcLayerSame, s.PcEdges)})   " +
                          $"sibling pairs {s.SibLayerSame}/{s.SibPairs} ({Pct(s.SibLayerSame, s.SibPairs)})");
        if (s.NakedList.Count > 0) Console.WriteLine($"    naked continuations: {string.Join("  ", s.NakedList)}");
        Console.WriteLine($"    collider-bearing objects with children: {s.ColliderWithKids}/{s.ColliderObjs} ({Pct(s.ColliderWithKids, s.ColliderObjs)})   " +
                          $"collider-only objects (no mesh/renderer/anim) with children: {s.PureColliderWithKids}/{s.PureColliderObjs} ({Pct(s.PureColliderWithKids, s.PureColliderObjs)})");
        Console.WriteLine($"    objects carrying the extra 11th transform float: {s.ExtraFloats}   values: " +
                          string.Join("  ", s.ExtraVals.OrderByDescending(x => x.Value).Take(8).Select(x => $"{x.Key} x{x.Value}")));
        foreach (var x in s.ExtraSamples) Console.WriteLine($"      {x}");
        string Ax(int[] a) => $"oddX={a[0]} oddY={a[1]} oddZ={a[2]} allDifferent={a[3]}";
        Console.WriteLine($"      non-uniform-scale axis pattern -- control (plain 10-float records): {Ax(s.Ctl)}");
        Console.WriteLine($"      same, 11-float records read as scale=floats[7..9]:                 {Ax(s.RdA)}");
        Console.WriteLine($"      same, 11-float records read as scale=floats[8..10]:                {Ax(s.RdB)}");
        Console.WriteLine($"    exact close-marker account (tag1Count == objects-1-endDepth): {s.ElisionOk} of {s.Files} files" +
                          (s.ElisionErr.Count == 0 ? "" : "   residual: " + string.Join("  ", s.ElisionErr.OrderByDescending(x => x.Value).Select(x => $"{x.Key}x{x.Value}"))));
        Console.WriteLine($"    pop-balance delta (tag1Count - (objects-1)) histogram: " +
                          string.Join("  ", s.BalanceDelta.OrderByDescending(x => x.Value).Take(10).Select(x => $"{x.Key}x{x.Value}")));
        Console.WriteLine($"    restricted to the {s.BalOkFiles} balance-clean byte-exact files: immediate-child {s.BalOkImm}/{s.BalOkPaths} ({Pct(s.BalOkImm, s.BalOkPaths)})");
        if (s.BalanceBad.Count > 0) { Console.WriteLine($"    close-marker account failures ({s.BalanceBad.Count}):"); foreach (var l in s.BalanceBad) Console.WriteLine($"      {l}"); }
        if (s.ImmBad.Count > 0) { Console.WriteLine("    immediate-child failures that are NOT dangling (first few):"); foreach (var l in s.ImmBad) Console.WriteLine($"      {l}"); }
    }

    static string Pct(int a, int b) => b == 0 ? "n/a" : $"{100.0 * a / b:0.0}%";

    public static void Run(string[] files, string which)
    {
        var variants = new List<(string label, bool pop, int trail, bool t8)>();
        if (which is "" or "both" or "all")
        {
            variants.Add(("rule A (greedy), doc 02 draft-9 sizing -- the published baseline", false, 5, false));
            variants.Add(("rule A (greedy) + t2fix + tag8fix", false, 1, true));
            variants.Add(("rule P (tag 1 closes the object), doc 02 draft-9 sizing", true, 5, false));
            variants.Add(("rule P + t2fix", true, 1, false));
            variants.Add(("rule P + t2fix + tag8fix  -- the candidate", true, 1, true));
        }
        else if (which == "A") variants.Add(("rule A (greedy) + t2fix + tag8fix", false, 1, true));
        else variants.Add(("rule P + t2fix + tag8fix", true, 1, true));

        foreach (var (label, pop, trail, t8) in variants)
        {
            var s = new Score();
            foreach (var f in files)
            {
                var b = File.ReadAllBytes(f);
                if (b.Length < 12) continue;
                var t = Parse(b, pop, trail, t8);
                if (t.Objs.Count == 0) continue;
                ScoreTree(t, s, Path.GetFileName(f));
            }
            Report(label, s);
        }
    }
}
