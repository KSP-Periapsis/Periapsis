// Recursive object-hierarchy walker that KEEPS what every other mode throws away: the
// per-object name string and its 10-float local transform (doc 02 SS4 -- position x3,
// rotation quaternion x,y,z,w, scale x3).
//
// Existing modes either validate chunk spans (walk), or keep name+depth only (namedump,
// depthcheck). Nothing anywhere in this project retained the transform floats, which is
// what doc 18 SS6 flagged as the blocking gap for confirming that a cfg-named thrust /
// gimbal / shroud transform exists in the mesh and finding out how it is oriented.
//
// Termination and parent/child threading follow doc 02 SS8.9 exactly (tag 0 child marker,
// plus bare "naked" object headers appearing where a chunk tag was expected, plus the
// adaptive 40/44-byte transform tolerance) -- reusing Header.TryLoose rather than
// re-deriving it. Mesh sizing implements doc 02 draft 9 (SS8.2.2 mesh sub-tag 20 as a
// bone-weight block, SS8.5 one [19] marker per submesh), which the older Next.MeshEnd used
// by `walk` predates; everything else defers to Walk.ChunkEnd.
//
// Output is tab-separated so a corpus script can consume it. Composed rotation is the
// product from the model root down to the object, in the order parent * child (see
// QMul / SelfTest below for the convention and its verification).
static class Xform
{
    static readonly HashSet<uint> KnownTags = new(){0,1,2,7,8,9,10,12,22,23,24,25,26,27,28,29,30,31,32};
    static readonly Dictionary<uint,int> Comps = new(){ {14,3},{15,2},{16,2},{17,3},{18,4} };

    public sealed class Node
    {
        public string Name = "";
        public int Depth;                        // rule A: byte-nesting depth
        public int Pos;
        public int Parent = -1;                  // rule A: whoever held the parse cursor
        public bool Naked;                       // reached as an un-prefixed header, not via tag 0
        public int LDepth;                       // rule B depth (see below)
        public int LParent = -1;                 // rule B parent
        public float[] T = new float[10];        // pos x3, rot x,y,z,w, scale x3
        public float[] Comp = new float[4];      // composed rotation under rule A
        public float[] LComp = new float[4];     // composed rotation under rule B
        public float[] CPos = new float[3];      // composed position under rule A
    }

    // ---- quaternion helpers -------------------------------------------------------
    // Components are stored (x,y,z,w) exactly as the file does (doc 02 SS4). Hamilton
    // product, which is also Unity's Quaternion operator* convention, so a "world"
    // rotation is parent-composed * local.
    public static float[] QMul(float[] a, float[] b) => new[]
    {
        a[3]*b[0] + a[0]*b[3] + a[1]*b[2] - a[2]*b[1],
        a[3]*b[1] - a[0]*b[2] + a[1]*b[3] + a[2]*b[0],
        a[3]*b[2] + a[0]*b[1] - a[1]*b[0] + a[2]*b[3],
        a[3]*b[3] - a[0]*b[0] - a[1]*b[1] - a[2]*b[2],
    };

    // rotate v by q:  v' = q v q^-1, expanded
    public static float[] QRot(float[] q, float[] v)
    {
        float x=q[0], y=q[1], z=q[2], w=q[3];
        float tx = 2*(y*v[2] - z*v[1]);
        float ty = 2*(z*v[0] - x*v[2]);
        float tz = 2*(x*v[1] - y*v[0]);
        return new[]
        {
            v[0] + w*tx + (y*tz - z*ty),
            v[1] + w*ty + (z*tx - x*tz),
            v[2] + w*tz + (x*ty - y*tx),
        };
    }

    // Hand-checkable verification of the convention above, printed on demand so the
    // composed figures in doc 18 are not taken on trust.
    public static void SelfTest()
    {
        var id  = new float[]{0,0,0,1};
        var rx90 = new float[]{0.70710678f,0,0,0.70710678f};        // +90 deg about X
        var ry90 = new float[]{0,0.70710678f,0,0.70710678f};        // +90 deg about Y
        var fwd = new float[]{0,0,1};
        void Show(string what, float[] v) =>
            Console.WriteLine($"  {what,-40} ({v[0],8:0.####},{v[1],8:0.####},{v[2],8:0.####})");
        Console.WriteLine("quaternion convention self-test (x,y,z,w storage order, Hamilton product):");
        Show("identity * +Z", QRot(id, fwd));
        Show("Rx(+90) * +Z   expect (0,-1,0)", QRot(rx90, fwd));
        Show("Ry(+90) * +Z   expect (1,0,0)", QRot(ry90, fwd));
        Show("(Rx90*Rx90) * +Z  expect (0,0,-1)", QRot(QMul(rx90,rx90), fwd));
        var comp = QMul(ry90, rx90);   // parent Ry90, child Rx90
        Show("parent Ry90 o child Rx90 applied to +Z", QRot(comp, fwd));
        Console.WriteLine("  (last line: child turns +Z to (0,-1,0), parent then turns that to (0,-1,0)" +
                          " since Ry leaves -Y alone -- expect (0,-1,0))");
    }

    // ---- mesh sizing, doc 02 draft 9 ---------------------------------------------
    static uint U32(byte[] b, long p) => BitConverter.ToUInt32(b, (int)p);

    // hdr points at the mesh header's constant 13
    static long MeshEnd9(byte[] b, long hdr, int e)
    {
        if (hdr + 12 > e) return -1;
        if (U32(b, hdr) != 13) return -1;
        uint vc = U32(b, hdr + 4), sub = U32(b, hdr + 8);
        if (vc > 400000 || sub < 1 || sub > 16) return -1;
        long p = hdr + 12;
        while (true)
        {
            if (p + 4 > e) return -1;
            uint t = U32(b, p);
            if (t == 19) break;
            if (t == 20)
            {
                // SS8.2.2 bone-weight block; tag word only when vertexCount == 0
                p += 4;
                if (vc == 0) continue;
                long need = (long)vc * 32;
                if (p + need + 8 > e) return -1;
                p += need;
                if (U32(b, p) != 21) return -1;
                uint bones = U32(b, p + 4);
                if (bones > 4096) return -1;
                p += 8 + (long)bones * 64;
                continue;
            }
            if (!Comps.TryGetValue(t, out int c)) return -1;
            p += 4 + (long)vc * c * 4;
        }
        for (uint i = 0; i < sub; i++)          // SS8.5: one [19] per submesh
        {
            if (p + 8 > e) return -1;
            if (U32(b, p) != 19) return -1;
            uint cnt = U32(b, p + 4);
            if (cnt % 3 != 0) return -1;
            p += 8;
            if (p + (long)cnt * 4 > e) return -1;
            if (vc > 0) for (uint k = 0; k < cnt; k++) if (U32(b, p + k * 4) >= vc) return -1;
            p += (long)cnt * 4;
        }
        return p;
    }

    // Tag 2 (animation, doc 02 SS8.10). Same layout, with one relaxation established by
    // measurement here: a curve may legitimately declare keyCount == 0. muprobe's shared
    // T2Parse rejects that (`if (keys == 0) return -1`), which is what left doc 02 SS8.10's
    // "4 of 144 tag-2 chunks unparsed" residue -- and, downstream, three whole files
    // non-byte-exact. Accepting a zero-key curve makes all three consume exactly to the
    // object-tree end, which is the falsification test for the relaxation.
    static long T2End(byte[] b, int start, int limit)
    {
        int p = start + 4;
        if (p + 4 > limit) return -1;
        uint clips = BitConverter.ToUInt32(b, p); p += 4;
        if (clips == 0 || clips > 64) return -1;
        for (uint c = 0; c < clips; c++)
        {
            if (T2Parse.StrictStr(b, ref p, limit) == null) return -1;
            if (p + 32 > limit) return -1;
            p += 28;                                            // 7 x u32 clip metadata
            uint curves = BitConverter.ToUInt32(b, p); p += 4;
            if (curves > 8192) return -1;
            for (uint k = 0; k < curves; k++)
            {
                if (T2Parse.StrictStr(b, ref p, limit) == null) return -1;   // target path, may be empty
                if (T2Parse.StrictStr(b, ref p, limit) == null) return -1;   // property name
                if (p + 16 > limit) return -1;
                p += 12;
                uint keys = BitConverter.ToUInt32(b, p); p += 4;
                if (keys > 200000) return -1;                   // 0 accepted -- see comment above
                long need = (long)keys * 20;
                if (p + need > limit) return -1;
                p += (int)need;
            }
        }
        if (T2Parse.StrictStr(b, ref p, limit) == null) return -1;           // default clip name
        if (p + 5 > limit) return -1;
        p += 5;
        return p;
    }

    // Public so the parenting probes (Parenting.cs, ChunkSeq.cs) can reuse the draft-9
    // chunk sizing without duplicating it. Sizing is not what those modes are testing.
    public static long ChunkEnd(byte[] b, int p, int e, ref uint lastVc)
    {
        uint tag = U32(b, p);
        switch (tag)
        {
            case 7:  if (p + 12 > e) return -1; lastVc = U32(b, p + 8);  return MeshEnd9(b, p + 4, e);
            case 25: if (p + 14 > e) return -1; lastVc = U32(b, p + 10); return MeshEnd9(b, p + 6, e);
            // doc 02 SS8.11: int32 x vertexCount of the mesh in the same object. A mesh with
            // vertexCount == 0 therefore contributes an empty array, i.e. the tag word only.
            case 32: return p + 4 + (long)lastVc * 4;
            case 2:  return T2End(b, p, e);
            default: return Walk.ChunkEnd(b, p, e, out _);
        }
    }

    // ---- the walk ----------------------------------------------------------------
    static long Walk2(byte[] b, int p, int limit, int depth, int parent, bool naked, List<Node> outList)
    {
        if (!Header.TryLoose(b, p, limit, out int q)) return -1;
        int np = p;
        string name = T2Parse.StrictStr(b, ref np, limit) ?? "";
        var n = new Node { Name = name, Depth = depth, Pos = p, Parent = parent, Naked = naked };
        for (int i = 0; i < 10; i++) n.T[i] = BitConverter.ToSingle(b, np + i * 4);
        int self = outList.Count;
        outList.Add(n);
        uint lastVc = 0;
        while (true)
        {
            if (q + 4 > limit) return q;
            uint tag = U32(b, q);
            if (tag == 0)
            {
                long c = Walk2(b, q + 4, limit, depth + 1, self, false, outList);
                if (c < 0) return q;
                q = (int)c; continue;
            }
            if (KnownTags.Contains(tag))
            {
                long end = ChunkEnd(b, q, limit, ref lastVc);
                if (end < 0 || end > limit) return q;
                q = (int)end; continue;
            }
            if (Header.Try(b, q, limit, out _))
            {
                long c = Walk2(b, q, limit, depth + 1, self, true, outList);
                if (c < 0) return q;
                q = (int)c; continue;
            }
            return q;
        }
    }

    // Parse one file into a flat pre-order object list with composed rotations filled in.
    // exact = the root object consumed precisely [rootStart, objectTreeEnd) (doc 02 SS8.9).
    public static List<Node> Parse(byte[] b, out bool exact, out int treeEnd, out long got)
    {
        treeEnd = Anchor.ObjectTreeEnd(b);
        int rootAt = 8;
        var objs = new List<Node>();
        got = -1;
        exact = false;
        if (T2Parse.StrictStr(b, ref rootAt, treeEnd) == null) return objs;
        got = Walk2(b, rootAt, treeEnd, 0, -1, false, objs);
        exact = got == treeEnd;
        for (int i = 0; i < objs.Count; i++)
        {
            var o = objs[i];
            var local = new[] { o.T[3], o.T[4], o.T[5], o.T[6] };
            // rule A -- doc 02 SS8.9 as written: a naked continuation becomes a child of
            // whichever object held the parse cursor.
            o.Comp = o.Parent < 0 ? local : QMul(objs[o.Parent].Comp, local);
            if (o.Parent < 0) o.CPos = new[] { o.T[0], o.T[1], o.T[2] };
            else
            {
                var pa = objs[o.Parent];
                var scaled = new[] { o.T[0] * pa.T[7], o.T[1] * pa.T[8], o.T[2] * pa.T[9] };
                var rot = QRot(pa.Comp, scaled);
                o.CPos = new[] { pa.CPos[0] + rot[0], pa.CPos[1] + rot[1], pa.CPos[2] + rot[2] };
            }
            // rule B -- the same bytes, reattaching a naked continuation as a SIBLING of the
            // object that had the cursor (i.e. to that object's own logical parent) instead
            // of as its child. Byte consumption is identical either way, so only an
            // independent oracle can choose between them; see doc 18 SS10.
            o.LParent = o.Parent < 0 ? -1 : (o.Naked ? objs[o.Parent].LParent : o.Parent);
            o.LDepth = o.LParent < 0 ? 0 : objs[o.LParent].LDepth + 1;
            o.LComp = o.LParent < 0 ? local : QMul(objs[o.LParent].LComp, local);
        }
        return objs;
    }

    // Invariant culture matters here, not cosmetics: the output is comma-separated, and a
    // locale whose decimal separator is also a comma silently turns every vector into
    // twice as many fields.
    static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;
    static string N(float f) => f.ToString("0.######", Inv);
    static string V3(float[] t, int off) => $"{N(t[off])},{N(t[off+1])},{N(t[off+2])}";
    static string V4(float[] t, int off) => $"{N(t[off])},{N(t[off+1])},{N(t[off+2])},{N(t[off+3])}";
    static string V(float[] v) => $"{N(v[0])},{N(v[1])},{N(v[2])}";

    public static void Run(string[] files, string root, string selector, string filter)
    {
        if (selector == "--selftest") { SelfTest(); return; }
        string rootFull = Path.GetFullPath(root).TrimEnd('\\', '/');

        IEnumerable<string> chosen = selector == "*" || selector.Length == 0
            ? files
            : files.Where(x => Path.GetFileName(x).Equals(selector, StringComparison.OrdinalIgnoreCase)
                            || x.Replace('/', '\\').EndsWith(selector.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase));
        var names = filter.Length == 0 ? Array.Empty<string>() : filter.Split(',', StringSplitOptions.RemoveEmptyEntries);

        int nFiles = 0, nExact = 0, nObjs = 0, nPrinted = 0;
        Console.WriteLine("# FILE\tpath\tversion\tobjects\texact\tgot\ttreeEnd");
        Console.WriteLine("# OBJ\tpath\tdepth\tparent\tname\tlocalPos\tlocalRot(x,y,z,w)\tlocalScale\t" +
                          "composedRot(x,y,z,w)\tcomposed+X\tcomposed+Y\tcomposed+Z\t" +
                          "naked\truleBdepth\truleBparent\truleBcomposedRot\truleBcomposed+Z\tcomposedPos");
        foreach (var f in chosen)
        {
            var b = File.ReadAllBytes(f);
            if (b.Length < 12) continue;
            uint ver = BitConverter.ToUInt32(b, 4);
            var objs = Parse(b, out bool exact, out int treeEnd, out long got);
            nFiles++; if (exact) nExact++; nObjs += objs.Count;
            string rel = Path.GetFullPath(f).StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)
                ? Path.GetFullPath(f).Substring(rootFull.Length).TrimStart('\\', '/').Replace('\\', '/')
                : Path.GetFileName(f);
            Console.WriteLine($"FILE\t{rel}\t{ver}\t{objs.Count}\t{(exact ? "yes" : "NO")}\t{got}\t{treeEnd}");
            foreach (var o in objs)
            {
                if (names.Length > 0 &&
                    !names.Any(n => o.Name.Contains(n, StringComparison.OrdinalIgnoreCase))) continue;
                string parent = o.Parent < 0 ? "-" : objs[o.Parent].Name;
                var ax = QRot(o.Comp, new float[]{1,0,0});
                var ay = QRot(o.Comp, new float[]{0,1,0});
                var az = QRot(o.Comp, new float[]{0,0,1});
                var lz = QRot(o.LComp, new float[]{0,0,1});
                string lparent = o.LParent < 0 ? "-" : objs[o.LParent].Name;
                Console.WriteLine($"OBJ\t{rel}\t{o.Depth}\t{parent}\t{o.Name}\t{V3(o.T,0)}\t{V4(o.T,3)}\t{V3(o.T,7)}\t" +
                                  $"{V4(o.Comp,0)}\t{V(ax)}\t{V(ay)}\t{V(az)}\t" +
                                  $"{(o.Naked ? 1 : 0)}\t{o.LDepth}\t{lparent}\t{V4(o.LComp,0)}\t{V(lz)}\t{V(o.CPos)}");
                nPrinted++;
            }
        }
        Console.WriteLine($"# files={nFiles} byteExact={nExact} objects={nObjs} printed={nPrinted}");
    }
}
