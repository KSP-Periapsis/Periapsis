// Composed mesh bounding box per .mu file -- the independent geometric oracle doc 09 SS1.5
// needs to test the drag-cube 18+3+3 layout hypothesis against.
//
// Nothing in muprobe retained vertex *values* composed into the part frame. `xforms` /
// `xformsp` keep per-object transforms but throw the geometry away; the mesh modes
// (mesh/stride/subtag/arrays) sample vertex statistics corpus-wide but never place a vertex
// in the part frame. This mode does the one missing composition:
//
//   world_vertex = M(object) * local_vertex
//   M(root)   = R(rootRot) * S(rootScale)          -- root TRANSLATION discarded, doc 18 SS10.8
//   M(child)  = M(parent) * T(pos) * R(rot) * S(scale)
//
// A full 3x4 matrix rather than a composed pos/rot/scale triple, because rotation combined
// with non-uniform scale is not representable as a TRS triple and several models have
// non-uniform scale. This is standard TRS composition, not anything specific to the original
// game.
//
// Tree construction is the rule-P walk of doc 02 SS8.9.1 (tag 1 closes the current object's
// chunk list), with the two byte-neutral sizing corrections it depends on (SS8.8.1 zero-material
// renderer = 12 bytes, SS8.10 tag-2 trailer = 1 byte). Those two live inside Parenting's
// private ChunkEnd, so the tag-8 test and the tag-2 sizing are restated here rather than
// re-derived; every other tag defers to Xform.ChunkEnd, and the mesh sub-array walk is
// MeshEnd9's, extended to capture sub-tag 14 (positions, doc 02 SS8.2) instead of only
// stepping over it. `exact` is reported per file so the walk can be checked against
// xformsp's published 701 of 702.
//
// Vertices are accumulated under two filters, because a drag cube is a property of what the
// part *renders*:
//   all   -- every mesh chunk (tag 7 and tag 25) in the file
//   rend  -- only meshes in an object whose own chunk list also carries tag 8, the renderer
//            (doc 02 SS8.8.1)
//
// Usage: bbox [<file|pathSuffix|*>]
static class BBox
{
    static readonly HashSet<uint> KnownTags = new(){0,1,2,7,8,9,10,12,22,23,24,25,26,27,28,29,30,31,32};
    static readonly Dictionary<uint,int> Comps = new(){ {14,3},{15,2},{16,2},{17,3},{18,4} };

    static uint U32(byte[] b, long p) => BitConverter.ToUInt32(b, (int)p);

    // ---- 3x4 affine matrix, row-major: m[r,0..2] linear, m[r,3] translation -----------
    public struct M34
    {
        public float[] M;
        public static M34 Identity() => new M34 { M = new float[]{1,0,0,0, 0,1,0,0, 0,0,1,0} };
        public float[] Apply(float x, float y, float z) => new[]
        {
            M[0]*x + M[1]*y + M[2]*z  + M[3],
            M[4]*x + M[5]*y + M[6]*z  + M[7],
            M[8]*x + M[9]*y + M[10]*z + M[11],
        };
    }

    static M34 Mul(M34 a, M34 b)
    {
        var r = new float[12];
        for (int i = 0; i < 3; i++)
        {
            for (int j = 0; j < 3; j++)
                r[i*4+j] = a.M[i*4+0]*b.M[0*4+j] + a.M[i*4+1]*b.M[1*4+j] + a.M[i*4+2]*b.M[2*4+j];
            r[i*4+3] = a.M[i*4+0]*b.M[3] + a.M[i*4+1]*b.M[7] + a.M[i*4+2]*b.M[11] + a.M[i*4+3];
        }
        return new M34 { M = r };
    }

    // T * R * S from the object's 10 stored floats (doc 02 SS4), optionally without T.
    static M34 Trs(float[] t, bool withTranslation)
    {
        float x = t[3], y = t[4], z = t[5], w = t[6];
        // rotation matrix from the quaternion as stored (x,y,z,w)
        float[] rot =
        {
            1-2*(y*y+z*z), 2*(x*y-z*w),   2*(x*z+y*w),
            2*(x*y+z*w),   1-2*(x*x+z*z), 2*(y*z-x*w),
            2*(x*z-y*w),   2*(y*z+x*w),   1-2*(x*x+y*y),
        };
        var m = new float[12];
        for (int i = 0; i < 3; i++)
        {
            m[i*4+0] = rot[i*3+0] * t[7];
            m[i*4+1] = rot[i*3+1] * t[8];
            m[i*4+2] = rot[i*3+2] * t[9];
            m[i*4+3] = withTranslation ? t[i] : 0f;
        }
        return new M34 { M = m };
    }

    // ---- accumulator ------------------------------------------------------------------
    public sealed class Box
    {
        public float[] Min = { float.MaxValue, float.MaxValue, float.MaxValue };
        public float[] Max = { float.MinValue, float.MinValue, float.MinValue };
        // vertex centroid, kept because the bounding box alone says nothing about which side
        // of it the geometry actually bunches up on -- which is the only handle in the vertex
        // data on distinguishing a +face from a -face.
        public double[] Sum = new double[3];
        public long N;
        public void Add(float[] v)
        {
            for (int i = 0; i < 3; i++)
            {
                if (v[i] < Min[i]) Min[i] = v[i];
                if (v[i] > Max[i]) Max[i] = v[i];
                Sum[i] += v[i];
            }
            N++;
        }
        public double Centroid(int i) => N == 0 ? 0 : Sum[i] / N;
        public bool Empty => N == 0;
        public float Size(int i) => Empty ? 0 : Max[i] - Min[i];
        public float Centre(int i) => Empty ? 0 : (Max[i] + Min[i]) * 0.5f;
    }

    sealed class Ctx
    {
        public byte[] B = Array.Empty<byte>();
        public int Limit;
        public Box All = new(), Rend = new(), Loc = new();
        public int Objects, Meshes, RendMeshes;
        // Loc is the renderer box computed with the ROOT object's whole transform treated as
        // identity, not merely its translation. doc 18 SS10.8 established that root rotation must
        // be applied when *placing a model in the part*; whether a precomputed bounds table was
        // captured before or after that rotation is a separate question, and 3 of 70 engine
        // models have a non-identity (yaw) root, so the two readings are distinguishable.
        public bool RootTrivial;
    }

    // ---- mesh sub-array walk: MeshEnd9 with sub-tag 14 captured -----------------------
    // hdr points at the mesh header's constant 13. `into` receives every position vertex
    // pushed through `xf`; null means "size only".
    static long MeshWalk(Ctx c, long hdr, (M34 xf, Box box)[]? sinks)
    {
        byte[] b = c.B; int e = c.Limit;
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
            if (!Comps.TryGetValue(t, out int comp)) return -1;
            long arr = p + 4;
            if (t == 14 && sinks != null)
            {
                if (arr + (long)vc * 12 > e) return -1;
                for (uint i = 0; i < vc; i++)
                {
                    long o = arr + (long)i * 12;
                    float vx = BitConverter.ToSingle(b, (int)o);
                    float vy = BitConverter.ToSingle(b, (int)o + 4);
                    float vz = BitConverter.ToSingle(b, (int)o + 8);
                    foreach (var (xf, box) in sinks) box.Add(xf.Apply(vx, vy, vz));
                }
            }
            p = arr + (long)vc * comp * 4;
        }
        for (uint i = 0; i < sub; i++)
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

    // ---- the rule-P walk --------------------------------------------------------------
    // Two passes over one object's chunk list are needed because a mesh (tag 7/25) can be
    // listed BEFORE the renderer (tag 8) that decides whether it counts, so the mesh offsets
    // are recorded first and only added to `Rend` once the list has been read to its close.
    static long Walk(Ctx c, int p, int depth, M34 parent, M34 parentLoc)
    {
        byte[] b = c.B; int limit = c.Limit;
        if (!Header.TryLoose(b, p, limit, out int q)) return -1;
        int np = p;
        if (T2Parse.StrictStr(b, ref np, limit) == null) return -1;
        var t = new float[10];
        for (int i = 0; i < 10; i++) t[i] = BitConverter.ToSingle(b, np + i * 4);
        // doc 18 SS10.8: the model root's stored position is authoring-scene junk, not part
        // geometry. Rotation and scale are applied; translation is dropped at depth 0 only.
        M34 me = depth == 0 ? Trs(t, false) : Mul(parent, Trs(t, true));
        // the Loc chain additionally treats the root's rotation and scale as identity
        M34 meLoc = depth == 0 ? M34.Identity() : Mul(parentLoc, Trs(t, true));
        if (depth == 0)
            c.RootTrivial = t[3] == 0 && t[4] == 0 && t[5] == 0 && Math.Abs(t[6]) == 1
                            && t[7] == 1 && t[8] == 1 && t[9] == 1;
        c.Objects++;

        var meshes = new List<long>();      // mesh header offsets found in this object
        bool renderer = false;
        // doc 02 SS8.11: tag 32 is int32 x the vertexCount of the mesh in the same object, so
        // the mesh's declared count has to survive to the tag-32 chunk. Losing this is not a
        // parse error, it is a silent 4-byte-per-vertex undercount, so it must be threaded.
        uint lastVc = 0;

        while (true)
        {
            if (q + 4 > limit) break;
            uint tag = U32(b, q);
            if (tag == 0)
            {
                long ch = Walk(c, q + 4, depth + 1, me, meLoc);
                if (ch < 0) break;
                q = (int)ch; continue;
            }
            if (tag == 1)
            {
                if (depth == 0) { q += 4; continue; }   // doc 02 SS8.9.1: measured, not fatal
                q += 4; break;
            }
            if (KnownTags.Contains(tag))
            {
                long end;
                if (tag == 7 || tag == 25)
                {
                    if (q + (tag == 7 ? 12 : 14) > limit) break;
                    lastVc = U32(b, q + (tag == 7 ? 8 : 10));
                    long hdr = q + (tag == 7 ? 4 : 6);
                    end = MeshWalk(c, hdr, null);             // size only on this pass
                    if (end > 0) meshes.Add(hdr);
                }
                else if (tag == 8) { renderer = true; end = Tag8End(b, q, limit); }
                else if (tag == 2) { end = T2EndTrail1(b, q, limit); }
                else end = Xform.ChunkEnd(b, q, limit, ref lastVc);
                if (end < 0 || end > limit) break;
                q = (int)end; continue;
            }
            if (Header.Try(b, q, limit, out _))
            {
                long ch = Walk(c, q, depth + 1, me, meLoc);
                if (ch < 0) break;
                q = (int)ch; continue;
            }
            break;
        }

        var sinks = renderer
            ? new[] { (me, c.All), (me, c.Rend), (meLoc, c.Loc) }
            : new[] { (me, c.All) };
        foreach (var hdr in meshes)
        {
            c.Meshes++;
            if (renderer) c.RendMeshes++;
            MeshWalk(c, hdr, sinks);
        }
        return q;
    }

    // doc 02 SS8.8.1 as corrected in Parenting.ChunkEnd: the zero-material renderer variant is
    // 12 bytes, detected by a zero at p+6, not a constant 6-byte tail.
    static long Tag8End(byte[] b, int p, int e)
    {
        if (p + 12 <= e && b[p + 6] == 0) return p + 12;
        uint unused = 0;                       // tag 8 never reads or writes lastVc
        return Xform.ChunkEnd(b, p, e, ref unused);
    }

    // doc 02 SS8.10: the tag-2 trailer is 1 byte after the default clip name, not 5. Xform's
    // copy still adds 5; Parenting's parameterised copy is private, so the one-byte form is
    // restated here. Byte consumption of the whole tree is what `exact` checks.
    static long T2EndTrail1(byte[] b, int start, int limit)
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
                if (T2Parse.StrictStr(b, ref p, limit) == null) return -1;
                if (T2Parse.StrictStr(b, ref p, limit) == null) return -1;
                if (p + 16 > limit) return -1;
                p += 12;
                uint keys = BitConverter.ToUInt32(b, p); p += 4;
                if (keys > 200000) return -1;
                long need = (long)keys * 20;
                if (p + need > limit) return -1;
                p += (int)need;
            }
        }
        if (T2Parse.StrictStr(b, ref p, limit) == null) return -1;
        if (p + 1 > limit) return -1;
        return p + 1;
    }

    static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;
    static string N(float f) => f.ToString("0.######", Inv);

    public static void Run(string[] files, string root, string selector)
    {
        string rootFull = Path.GetFullPath(root).TrimEnd('\\', '/');
        string want = selector.Replace('/', Path.DirectorySeparatorChar);
        IEnumerable<string> chosen = selector is "*" or ""
            ? files
            : files.Where(x => Path.GetFileName(x).Equals(selector, StringComparison.OrdinalIgnoreCase)
                            || x.EndsWith(want, StringComparison.OrdinalIgnoreCase));

        Console.WriteLine("# path\tversion\tobjects\texact\tmeshes\trendMeshes\tvertsAll\tvertsRend\t" +
                          "allMinX\tallMinY\tallMinZ\tallMaxX\tallMaxY\tallMaxZ\t" +
                          "rendMinX\trendMinY\trendMinZ\trendMaxX\trendMaxY\trendMaxZ\t" +
                          "locMinX\tlocMinY\tlocMinZ\tlocMaxX\tlocMaxY\tlocMaxZ\trootTrivial\t" +
                          "locCentroidX\tlocCentroidY\tlocCentroidZ");
        int nFiles = 0, nExact = 0, nEmpty = 0;
        foreach (var f in chosen)
        {
            var b = File.ReadAllBytes(f);
            if (b.Length < 12) continue;
            uint ver = BitConverter.ToUInt32(b, 4);
            int treeEnd = Anchor.ObjectTreeEnd(b);
            int rootAt = 8;
            var c = new Ctx { B = b, Limit = treeEnd };
            long got = -1;
            if (T2Parse.StrictStr(b, ref rootAt, treeEnd) != null)
                got = Walk(c, rootAt, 0, M34.Identity(), M34.Identity());
            bool exact = got == treeEnd;
            nFiles++; if (exact) nExact++; if (c.Rend.Empty) nEmpty++;
            string rel = Path.GetFullPath(f).StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)
                ? Path.GetFullPath(f).Substring(rootFull.Length).TrimStart('\\', '/').Replace('\\', '/')
                : Path.GetFileName(f);
            string Bx(Box x) => x.Empty
                ? "\t\t\t\t\t"
                : $"{N(x.Min[0])}\t{N(x.Min[1])}\t{N(x.Min[2])}\t{N(x.Max[0])}\t{N(x.Max[1])}\t{N(x.Max[2])}";
            Console.WriteLine($"{rel}\t{ver}\t{c.Objects}\t{(exact ? "yes" : "NO")}\t{c.Meshes}\t{c.RendMeshes}\t" +
                              $"{c.All.N}\t{c.Rend.N}\t{Bx(c.All)}\t{Bx(c.Rend)}\t{Bx(c.Loc)}\t" +
                              $"{(c.RootTrivial ? 1 : 0)}\t" +
                              (c.Loc.Empty ? "\t\t"
                               : $"{N((float)c.Loc.Centroid(0))}\t{N((float)c.Loc.Centroid(1))}" +
                                 $"\t{N((float)c.Loc.Centroid(2))}"));
        }
        Console.WriteLine($"# files={nFiles} byteExact={nExact} noRendererMesh={nEmpty}");
    }
}
