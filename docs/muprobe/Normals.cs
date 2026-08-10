// Decide whether mesh sub-array 17 holds normals or tangents.
// Method: the mesh is its own oracle. Compute face normals from the mesh's own positions and
// indices, then measure the angle between those and sub-array 17's xyz.
//   |dot| ~ 1  => array is normals (parallel to the surface normal)
//   |dot| ~ 0  => array is tangents (lies in the surface plane, perpendicular to the normal)
static class Normals
{
    struct V3 { public double X, Y, Z; }
    static V3 Sub(V3 a, V3 b) => new V3 { X = a.X - b.X, Y = a.Y - b.Y, Z = a.Z - b.Z };
    static V3 Cross(V3 a, V3 b) => new V3 { X = a.Y * b.Z - a.Z * b.Y, Y = a.Z * b.X - a.X * b.Z, Z = a.X * b.Y - a.Y * b.X };
    static double Dot(V3 a, V3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    static double Len(V3 a) => Math.Sqrt(Dot(a, a));
    static V3 Norm(V3 a) { double l = Len(a); return l < 1e-12 ? new V3() : new V3 { X = a.X / l, Y = a.Y / l, Z = a.Z / l }; }

    public static void Run(string[] files)
    {
        long nVerts = 0;
        var hist = new int[11];          // |dot| bucketed 0.0..1.0
        double sumAbsDot = 0;
        int meshes = 0, degenerate = 0;
        int wPlusMinusOne = 0, wZero = 0, wOther = 0;
        var perFileFirst = new List<string>();

        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            int treeEnd = Anchor.ObjectTreeEnd(b);
            foreach (var (s, e) in MeshProbe.EnumSpans(b, treeEnd))
            {
                if (BitConverter.ToUInt32(b, s) != 7 || s + 20 > e) continue;
                if (BitConverter.ToUInt32(b, s + 4) != 13 || BitConverter.ToUInt32(b, s + 16) != 14) continue;
                uint vc = BitConverter.ToUInt32(b, s + 8);
                uint sub = BitConverter.ToUInt32(b, s + 12);
                if (vc < 3 || vc > 300000 || sub == 0 || sub > 8) continue;

                long p = s + 20;
                long posOff = p;
                p += (long)vc * 12;                          // 14: positions, 3 comps
                if (p + 4 > e) continue;
                if (BitConverter.ToUInt32(b, (int)p) != 15) continue;
                p += 4 + (long)vc * 8;                       // 15: uv, 2 comps
                if (p + 4 > e) continue;
                if (BitConverter.ToUInt32(b, (int)p) == 16)
                    p += 4 + (long)vc * 8;                   // 16: uv2, optional
                if (p + 4 > e) continue;
                if (BitConverter.ToUInt32(b, (int)p) != 17) continue;
                p += 4;
                long fourOff = p;
                p += (long)vc * 16;                          // 17: 4 comps
                if (p > e) continue;

                // indices
                var tris = new List<(uint a, uint b, uint c)>();
                var r = new R(b, (int)p);
                bool ok = true;
                for (uint i = 0; i < sub; i++)
                {
                    if (!r.Can(4)) { ok = false; break; }
                    uint cnt = r.U32();
                    if (cnt == 0 || cnt % 3 != 0 || cnt > 600000 || !r.Can((int)cnt * 4)) { ok = false; break; }
                    for (uint k = 0; k < cnt; k += 3)
                    {
                        uint i0 = r.U32(), i1 = r.U32(), i2 = r.U32();
                        if (i0 >= vc || i1 >= vc || i2 >= vc) { ok = false; break; }
                        tris.Add((i0, i1, i2));
                    }
                    if (!ok) break;
                }
                if (!ok || tris.Count == 0) continue;

                V3 P(uint i) => new V3
                {
                    X = BitConverter.ToSingle(b, (int)(posOff + i * 12 + 0)),
                    Y = BitConverter.ToSingle(b, (int)(posOff + i * 12 + 4)),
                    Z = BitConverter.ToSingle(b, (int)(posOff + i * 12 + 8))
                };

                // accumulate area-weighted face normals per vertex
                var acc = new V3[vc];
                foreach (var t in tris)
                {
                    var fn = Cross(Sub(P(t.b), P(t.a)), Sub(P(t.c), P(t.a)));
                    foreach (var i in new[] { t.a, t.b, t.c })
                    { acc[i].X += fn.X; acc[i].Y += fn.Y; acc[i].Z += fn.Z; }
                }

                meshes++;
                int sampled = 0;
                for (uint i = 0; i < vc && sampled < 64; i++)
                {
                    var n = Norm(acc[i]);
                    if (Len(acc[i]) < 1e-12) { degenerate++; continue; }
                    float ax = BitConverter.ToSingle(b, (int)(fourOff + i * 16 + 0));
                    float ay = BitConverter.ToSingle(b, (int)(fourOff + i * 16 + 4));
                    float az = BitConverter.ToSingle(b, (int)(fourOff + i * 16 + 8));
                    float aw = BitConverter.ToSingle(b, (int)(fourOff + i * 16 + 12));
                    var a = Norm(new V3 { X = ax, Y = ay, Z = az });
                    if (Len(new V3 { X = ax, Y = ay, Z = az }) < 1e-6) { degenerate++; continue; }

                    double d = Math.Abs(Dot(a, n));
                    if (d > 1) d = 1;
                    hist[(int)(d * 10)]++;
                    sumAbsDot += d; nVerts++; sampled++;

                    if (Math.Abs(Math.Abs(aw) - 1f) < 0.02f) wPlusMinusOne++;
                    else if (Math.Abs(aw) < 0.02f) wZero++;
                    else wOther++;
                }

                if (perFileFirst.Count < 6 && vc == 24)
                {
                    var n0 = Norm(acc[0]);
                    float x = BitConverter.ToSingle(b, (int)(fourOff + 0));
                    float y = BitConverter.ToSingle(b, (int)(fourOff + 4));
                    float z = BitConverter.ToSingle(b, (int)(fourOff + 8));
                    float w = BitConverter.ToSingle(b, (int)(fourOff + 12));
                    perFileFirst.Add($"  {Path.GetFileName(f),-28} v0 faceNormal=({n0.X:0.###},{n0.Y:0.###},{n0.Z:0.###})  array17=({x:0.###},{y:0.###},{z:0.###},{w:0.###})");
                }
            }
        }

        Console.WriteLine($"meshes analysed: {meshes}   vertices sampled: {nVerts}   skipped degenerate: {degenerate}\n");
        Console.WriteLine($"mean |dot(array17.xyz, computedFaceNormal)| = {(nVerts > 0 ? sumAbsDot / nVerts : 0):0.####}\n");
        Console.WriteLine("|dot| histogram (0.0 = perpendicular/tangent, 1.0 = parallel/normal):");
        for (int i = 0; i < 11; i++)
        {
            double lo = i / 10.0;
            int bar = nVerts > 0 ? (int)(hist[i] * 60.0 / Math.Max(1, hist.Max())) : 0;
            Console.WriteLine($"  {lo:0.0}-{lo + 0.1:0.0}  {hist[i],8}  {new string('#', bar)}");
        }
        Console.WriteLine($"\nfourth component: |w|==1 -> {wPlusMinusOne}   w==0 -> {wZero}   other -> {wOther}");
        if (perFileFirst.Count > 0)
        {
            Console.WriteLine("\n24-vertex meshes, first vertex (face normal vs array 17):");
            foreach (var l in perFileFirst) Console.WriteLine(l);
        }
    }
}
