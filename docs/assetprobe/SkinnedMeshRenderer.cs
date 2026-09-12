// SkinnedMeshRenderer (classId 137) tail -- the bytes after the shared Renderer prefix that RendererMode
// (Renderer.cs) already validates through m_Materials and the post-materials Renderer-base tail (static
// batch info, static batch root, probe anchor, light-probe-volume override, sorting fields -- all measured
// zero on 8,507 of 8,507 there, consistent with those being shared-but-unused Renderer fields on a skinned
// object). Doc 14 SS7.19.6 states plainly that everything past that point is undecoded: a residual slop of
// 80 to 524 bytes across 15 buckets, described there only as "SkinnedMeshRenderer's own bone/blend-shape/
// bounds tail". This file specifies that tail.
//
// Starting hypothesis, from the public Unity engine type tree for SkinnedMeshRenderer (AssetRipper/
// TypeTreeDumps, exact version match for 2019.4.18f1 -- same provenance category as Renderer.cs and
// Transform.cs; no decompiled game code consulted):
//   int32   m_Quality
//   bool    m_UpdateWhenOffscreen
//   bool    m_SkinnedMotionVectors
//           align to 4
//   PPtr<Mesh>              m_Mesh                 12
//   vector<PPtr<Transform>> m_Bones                4 + n*12
//   vector<float>           m_BlendShapeWeights     4 + n*4
//   PPtr<Transform>         m_RootBone             12
//   AABB m_AABB { Vector3f m_Center; Vector3f m_Extent; }   24
//   bool    m_DirtyAABB
//           align to 4
//
// The arithmetic check that makes this more than a guess, done by hand before writing the parser: every one
// of the 15 slop values doc 14 SS7.19.6 records is congruent to 68 (mod 12) -- 80,92,116,200,212,224,236,
// 248,284,296,332,344,356,488,524 all satisfy (slop-68)%12==0, giving bone counts 1,2,4,11,12,13,14,15,18,
// 19,22,23,24,35,38. 68 is exactly the fixed-size total of every field above with m_Bones and
// m_BlendShapeWeights both empty (4+1+1+2pad+12+4+4+12+24+1+3pad = 68), so a pure "extra bones, zero
// blendshapes" model already explains all 15 buckets with no free parameter left over. That is the
// falsifiable prediction this parser tests at full corpus scale, not just on the 15 distinct totals.
using System.Text;

class SkinnedTailInfo
{
    public int Quality;
    public byte UpdateWhenOffscreen, SkinnedMotionVectors;
    public ComponentRef Mesh = new();
    public List<ComponentRef> Bones = new();
    public float[] BlendShapeWeights = Array.Empty<float>();
    public ComponentRef RootBone = new();
    public float[] AabbCenter = new float[3], AabbExtent = new float[3];
    public byte DirtyAABB;
    public long ParseEnd = -1;
    public string? Error;
}

static class SkinnedTailParser
{
    public static SkinnedTailInfo Parse(byte[] b, long tailStart, long objEnd)
    {
        var s = new SkinnedTailInfo();
        try
        {
            var le = new LE(b, (int)tailStart);
            long objStart = tailStart; // alignment below is relative to the whole object; the shared Renderer
                                        // prefix RendererParser already consumed is itself a multiple of 4, so
                                        // aligning relative to tailStart is equivalent.
            bool Can(int n) => le.P + n <= objEnd;

            if (!Can(6)) { s.Error = "quality/flags"; return s; }
            s.Quality = le.I32();
            s.UpdateWhenOffscreen = le.U8();
            s.SkinnedMotionVectors = le.U8();
            Align(le, objStart);

            if (!Can(12)) { s.Error = "mesh"; return s; }
            s.Mesh = new ComponentRef { FileId = le.I32(), PathId = le.I64() };

            if (!Can(4)) { s.Error = "bones-count"; return s; }
            int nBones = le.I32();
            if (nBones < 0 || (long)nBones * 12 > objEnd - le.P) { s.Error = "bones-count-implausible"; return s; }
            for (int i = 0; i < nBones; i++)
            {
                if (!Can(12)) { s.Error = "bone-entry"; return s; }
                s.Bones.Add(new ComponentRef { FileId = le.I32(), PathId = le.I64() });
            }

            if (!Can(4)) { s.Error = "blendshape-count"; return s; }
            int nBsw = le.I32();
            if (nBsw < 0 || (long)nBsw * 4 > objEnd - le.P) { s.Error = "blendshape-count-implausible"; return s; }
            s.BlendShapeWeights = new float[nBsw];
            for (int i = 0; i < nBsw; i++) { if (!Can(4)) { s.Error = "blendshape-entry"; return s; } s.BlendShapeWeights[i] = BitConverter.ToSingle(b, le.P); le.P += 4; }

            if (!Can(12)) { s.Error = "rootbone"; return s; }
            s.RootBone = new ComponentRef { FileId = le.I32(), PathId = le.I64() };

            if (!Can(24)) { s.Error = "aabb"; return s; }
            for (int i = 0; i < 3; i++) { s.AabbCenter[i] = BitConverter.ToSingle(b, le.P); le.P += 4; }
            for (int i = 0; i < 3; i++) { s.AabbExtent[i] = BitConverter.ToSingle(b, le.P); le.P += 4; }

            if (!Can(1)) { s.Error = "dirtyaabb"; return s; }
            s.DirtyAABB = le.U8();
            Align(le, objStart);

            s.ParseEnd = le.P;
        }
        catch (Exception ex) { s.Error = ex.GetType().Name; }
        return s;
    }

    static void Align(LE le, long objStart)
    {
        int rel = (int)(le.P - objStart);
        int rem = rel % 4;
        if (rem != 0) le.P += 4 - rem;
    }
}

static class SkinnedTailMode
{
    class Resolver
    {
        public string DataDir = "";
        public Dictionary<string, FileIndex> Index = new(StringComparer.OrdinalIgnoreCase);

        public static Resolver Build(string[] files)
        {
            var res = new Resolver { DataDir = Path.GetDirectoryName(Path.GetFullPath(files[0]))! };
            foreach (var f in files) { var fi = ExternalsMode.IndexFile(f); if (fi != null) res.Index[fi.Path] = fi; }
            var extra = new List<string>();
            foreach (var fi in res.Index.Values.ToList())
                foreach (var e in fi.Externals)
                {
                    var p = ExternalsMode.ResolveExternalPath(res.DataDir, e.PathName);
                    if (p != null && !res.Index.ContainsKey(p)) extra.Add(p);
                }
            foreach (var p in extra.Distinct()) { var fi = ExternalsMode.IndexFile(p); if (fi != null) res.Index[fi.Path] = fi; }
            return res;
        }

        public (FileIndex? fi, ObjEntry? obj) Resolve(FileIndex self, int fileId, long pathId)
        {
            if (pathId == 0 && fileId == 0) return (null, null);
            FileIndex? target = self;
            if (fileId != 0)
            {
                int i = fileId - 1;
                if (i < 0 || i >= self.Externals.Count) return (null, null);
                var p = ExternalsMode.ResolveExternalPath(DataDir, self.Externals[i].PathName);
                if (p == null || !Index.TryGetValue(p, out target)) return (null, null);
            }
            if (target == null || !target.ByPathId.TryGetValue(pathId, out var o)) return (null, null);
            return (target, o);
        }
    }

    public static void Run(string[] files)
    {
        var res = Resolver.Build(files);

        long objects = 0, prefixOk = 0, tailOk = 0, slop0 = 0;
        var slopHist = new Dictionary<long, long>();
        var errors = new Dictionary<string, long>();
        var boneCountHist = new Dictionary<int, long>();
        long meshNull = 0, meshResolved = 0, meshIsMesh = 0;
        var meshNotMesh = new List<string>();
        var meshUnresolved = new List<string>();
        long bonesTotal = 0, bonesResolved = 0, bonesIsTransform = 0;
        var boneNotTransform = new List<string>();
        long rootBoneNull = 0, rootBoneResolved = 0, rootBoneIsTransform = 0;
        long bswTotal = 0, bswNonZeroCount = 0;
        long aabbFinite = 0, aabbExtentNonNegative = 0;
        long dirtyAabbTrue = 0;

        foreach (var f in files.OrderBy(x => x))
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var self = res.Index[Path.GetFullPath(f)];

            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 137) continue;
                long s = pf.H.DataOffset + o.ByteOffset, e = s + o.ByteSize;
                objects++;

                var ri = RendererParser.Parse(b, s, e, 137);
                if (ri.Error != null) { errors[$"prefix:{ri.Error}"] = errors.TryGetValue($"prefix:{ri.Error}", out var pc) ? pc + 1 : 1; continue; }
                prefixOk++;

                var ti = SkinnedTailParser.Parse(b, ri.ParseEnd, e);
                if (ti.Error != null) { errors[$"tail:{ti.Error}"] = errors.TryGetValue($"tail:{ti.Error}", out var tc) ? tc + 1 : 1; continue; }
                tailOk++;

                long slop = e - ti.ParseEnd;
                slopHist[slop] = slopHist.TryGetValue(slop, out var sc) ? sc + 1 : 1;
                if (slop == 0) slop0++;
                boneCountHist[ti.Bones.Count] = boneCountHist.TryGetValue(ti.Bones.Count, out var bc) ? bc + 1 : 1;

                // oracle 1: m_Mesh resolves to classId 43 (Mesh), or is the null reference.
                if (ti.Mesh.FileId == 0 && ti.Mesh.PathId == 0) meshNull++;
                else
                {
                    var (mf, mo) = res.Resolve(self, ti.Mesh.FileId, ti.Mesh.PathId);
                    if (mo == null || mf == null) { if (meshUnresolved.Count < 20) meshUnresolved.Add($"{Path.GetFileName(f)} pathId={o.PathId} -> fileId={ti.Mesh.FileId} pathId={ti.Mesh.PathId}"); }
                    else
                    {
                        meshResolved++;
                        int cid = mf.ClassOf(mo);
                        if (cid == 43) meshIsMesh++;
                        else if (meshNotMesh.Count < 20) meshNotMesh.Add($"{Path.GetFileName(f)} pathId={o.PathId} -> {mf.Name} pathId={ti.Mesh.PathId} classId={cid}");
                    }
                }

                // oracle 2: every m_Bones entry resolves to classId 4 or 224 (Transform).
                foreach (var bn in ti.Bones)
                {
                    bonesTotal++;
                    if (bn.FileId == 0 && bn.PathId == 0) continue; // null bone slot -- legal, not resolved
                    var (bf, bo) = res.Resolve(self, bn.FileId, bn.PathId);
                    if (bo == null || bf == null) continue;
                    bonesResolved++;
                    int cid = bf.ClassOf(bo);
                    if (cid == 4 || cid == 224) bonesIsTransform++;
                    else if (boneNotTransform.Count < 20) boneNotTransform.Add($"{Path.GetFileName(f)} pathId={o.PathId} bone -> {bf.Name} pathId={bn.PathId} classId={cid}");
                }

                // oracle 3: m_RootBone is null or resolves to a Transform.
                if (ti.RootBone.FileId == 0 && ti.RootBone.PathId == 0) rootBoneNull++;
                else
                {
                    var (rf, ro) = res.Resolve(self, ti.RootBone.FileId, ti.RootBone.PathId);
                    if (ro != null && rf != null)
                    {
                        rootBoneResolved++;
                        if (rf.ClassOf(ro) == 4 || rf.ClassOf(ro) == 224) rootBoneIsTransform++;
                    }
                }

                // oracle 4: blend shape weights plausibility, and AABB physical plausibility.
                bswTotal += ti.BlendShapeWeights.Length;
                if (ti.BlendShapeWeights.Any(w => w != 0f)) bswNonZeroCount++;
                bool finite = ti.AabbCenter.All(v => !float.IsNaN(v) && !float.IsInfinity(v)) &&
                              ti.AabbExtent.All(v => !float.IsNaN(v) && !float.IsInfinity(v));
                if (finite) aabbFinite++;
                if (ti.AabbExtent.All(v => v >= 0f)) aabbExtentNonNegative++;
                if (ti.DirtyAABB != 0) dirtyAabbTrue++;
            }
        }

        Console.WriteLine($"===== SkinnedMeshRenderer tail, {files.Length} files (classId 137) =====");
        Console.WriteLine($"objects found                                   : {objects}");
        Console.WriteLine($"shared Renderer prefix parsed ok                 : {prefixOk} of {objects}");
        Console.WriteLine($"tail hypothesis parsed structurally ok           : {tailOk} of {prefixOk}");
        Console.WriteLine($"parse lands EXACTLY on the object's own end      : {slop0} of {tailOk}");
        Console.WriteLine("slop histogram (objEnd - parseEnd), all buckets   :");
        foreach (var kv in slopHist.OrderBy(x => x.Key)) Console.WriteLine($"    slop={kv.Key,-6} x{kv.Value}");
        if (errors.Count > 0) { Console.WriteLine("parse errors:"); foreach (var kv in errors.OrderByDescending(x => x.Value)) Console.WriteLine($"    {kv.Key} x{kv.Value}"); }

        Console.WriteLine($"\nm_Bones.Count histogram:");
        foreach (var kv in boneCountHist.OrderBy(x => x.Key)) Console.WriteLine($"    n={kv.Key,-4} x{kv.Value}");

        Console.WriteLine($"\n-- oracle 1: m_Mesh --");
        Console.WriteLine($"null (no mesh)                                   : {meshNull} of {tailOk}");
        Console.WriteLine($"non-null resolving to a real object              : {meshResolved} of {tailOk - meshNull}");
        Console.WriteLine($"    of those, target classId == 43 (Mesh)        : {meshIsMesh} of {meshResolved}");
        foreach (var s in meshNotMesh) Console.WriteLine($"    NOT-A-MESH  {s}");
        foreach (var s in meshUnresolved) Console.WriteLine($"    UNRESOLVED  {s}");

        Console.WriteLine($"\n-- oracle 2: m_Bones entries --");
        Console.WriteLine($"total bone slots                                 : {bonesTotal}");
        Console.WriteLine($"non-null slots resolving to a real object        : {bonesResolved} of {bonesTotal}");
        Console.WriteLine($"    of those, target classId == 4 or 224 (Transform): {bonesIsTransform} of {bonesResolved}");
        foreach (var s in boneNotTransform) Console.WriteLine($"    NOT-A-TRANSFORM {s}");

        Console.WriteLine($"\n-- oracle 3: m_RootBone --");
        Console.WriteLine($"null                                             : {rootBoneNull} of {tailOk}");
        Console.WriteLine($"non-null resolving to a real object              : {rootBoneResolved} of {tailOk - rootBoneNull}");
        Console.WriteLine($"    of those, target classId == 4 or 224 (Transform): {rootBoneIsTransform} of {rootBoneResolved}");

        Console.WriteLine($"\n-- oracle 4: m_BlendShapeWeights / m_AABB plausibility --");
        Console.WriteLine($"total blend-shape-weight entries                 : {bswTotal}");
        Console.WriteLine($"objects with at least one non-zero weight        : {bswNonZeroCount} of {tailOk}");
        Console.WriteLine($"m_AABB center+extent all finite (no NaN/Inf)     : {aabbFinite} of {tailOk}");
        Console.WriteLine($"m_AABB extent components all >= 0                : {aabbExtentNonNegative} of {tailOk}");
        Console.WriteLine($"m_DirtyAABB true                                 : {dirtyAabbTrue} of {tailOk}");
    }

    // ---- mode: skinnedtailksc -- restrict the same oracles to the 33 facility tier prefabs (doc 17 SS8.3's
    // 12 SkinnedMeshRenderer count), by walking the same scene-root cohort RendererMode.Ksc already uses.
    public static void Ksc(string[] files, string which, string pattern)
    {
        var res = Resolver.Build(files);
        var f = files.First(x => Path.GetFileName(x).Equals(which, StringComparison.OrdinalIgnoreCase));
        var b = File.ReadAllBytes(f);
        var pf = SerializedFileParser.Parse(b);
        var self = res.Index[Path.GetFullPath(f)];
        var go = new Dictionary<long, GameObjectInfo>();
        var tr = new Dictionary<long, TransformInfo>();
        var trOfGo = new Dictionary<long, long>();
        foreach (var o in pf.Objects)
        {
            if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
            int cid = pf.Types[o.TypeId].ClassId;
            long s = pf.H.DataOffset + o.ByteOffset;
            if (cid == 1) { var g = GameObjectParser.Parse(b, s, s + o.ByteSize); if (g.Error == null) go[o.PathId] = g; }
            else if (cid == 4 || cid == 224) { var x = TransformParser.Parse(b, s, s + o.ByteSize); if (x.Error == null) tr[o.PathId] = x; }
        }
        foreach (var (tp, x) in tr) if (x.GameObject.FileId == 0) trOfGo[x.GameObject.PathId] = tp;

        var rx = new System.Text.RegularExpressions.Regex(pattern);
        var cohort = new HashSet<long>();
        void Walk(long trPathId)
        {
            if (!tr.TryGetValue(trPathId, out var x)) return;
            if (x.GameObject.FileId != 0 || !go.ContainsKey(x.GameObject.PathId)) return;
            cohort.Add(x.GameObject.PathId);
            foreach (var c in x.Children) if (c.FileId == 0) Walk(c.PathId);
        }
        foreach (var (pid, g) in go)
        {
            if (!rx.IsMatch(g.Name)) continue;
            if (!trOfGo.TryGetValue(pid, out var tp) || !tr.TryGetValue(tp, out var rt)) continue;
            if (!(rt.Father.FileId == 0 && rt.Father.PathId == 0)) continue;
            Walk(tp);
        }

        long objects = 0, tailOk = 0, slop0 = 0, meshIsMesh = 0, bonesTotal = 0, bonesIsTransform = 0, rootBoneIsTransform = 0;
        var names = new List<string>();
        foreach (var o in pf.Objects)
        {
            if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 137) continue;
            long s = pf.H.DataOffset + o.ByteOffset, e = s + o.ByteSize;
            var ri = RendererParser.Parse(b, s, e, 137);
            if (ri.Error != null || ri.GameObject.FileId != 0 || !cohort.Contains(ri.GameObject.PathId)) continue;
            objects++;
            var ti = SkinnedTailParser.Parse(b, ri.ParseEnd, e);
            if (ti.Error != null) continue;
            tailOk++;
            if (e - ti.ParseEnd == 0) slop0++;
            var (mf, mo) = res.Resolve(self, ti.Mesh.FileId, ti.Mesh.PathId);
            bool meshOk = mo != null && mf != null && mf.ClassOf(mo) == 43;
            if (meshOk) meshIsMesh++;
            foreach (var bn in ti.Bones)
            {
                bonesTotal++;
                var (bf, bo) = res.Resolve(self, bn.FileId, bn.PathId);
                if (bo != null && bf != null && (bf.ClassOf(bo) == 4 || bf.ClassOf(bo) == 224)) bonesIsTransform++;
            }
            var (rf, ro) = res.Resolve(self, ti.RootBone.FileId, ti.RootBone.PathId);
            if (ro != null && rf != null && (rf.ClassOf(ro) == 4 || rf.ClassOf(ro) == 224)) rootBoneIsTransform++;
            string meshName = meshOk ? MeshNameOf(b, pf.H.DataOffset, mo!) : "?";
            names.Add($"pathId={o.PathId} bones={ti.Bones.Count} mesh={(ti.Mesh.FileId != 0 ? "cross-file:" : "")}{meshName}");
        }
        Console.WriteLine($"===== facility cohort in {which}, SkinnedMeshRenderer (classId 137) =====");
        Console.WriteLine($"objects in cohort                               : {objects}");
        Console.WriteLine($"tail parsed, exact byte consumption             : {slop0} of {tailOk}");
        Console.WriteLine($"m_Mesh resolves to classId 43                   : {meshIsMesh} of {tailOk}");
        Console.WriteLine($"m_Bones entries resolve to Transform             : {bonesIsTransform} of {bonesTotal}");
        Console.WriteLine($"m_RootBone resolves to Transform                 : {rootBoneIsTransform} of {tailOk}");
        foreach (var n in names) Console.WriteLine($"    {n}");
    }

    static string MeshNameOf(byte[] b, uint dataOffset, ObjEntry o)
    {
        long s = dataOffset + o.ByteOffset;
        int len = BitConverter.ToInt32(b, (int)s);
        if (len <= 0 || len > 255) return "?";
        return System.Text.Encoding.ASCII.GetString(b, (int)s + 4, len);
    }

    // Raw hex dump of one SkinnedMeshRenderer, with both the shared-prefix and tail parse annotated --
    // for inspecting any disagreement by hand.
    public static void Hex(string[] files, string which, long pathId)
    {
        var f = files.First(x => Path.GetFileName(x).Equals(which, StringComparison.OrdinalIgnoreCase));
        var b = File.ReadAllBytes(f);
        var pf = SerializedFileParser.Parse(b);
        var o = pf.Objects.First(x => x.PathId == pathId);
        int cid = pf.Types[o.TypeId].ClassId;
        long s = pf.H.DataOffset + o.ByteOffset, e = s + o.ByteSize;
        Console.WriteLine($"{which} pathId={pathId} classId={cid} byteSize={o.ByteSize}");
        var sb = new StringBuilder();
        for (int i = 0; i < o.ByteSize; i++)
        {
            if (i % 16 == 0) { if (i != 0) sb.Append('\n'); sb.Append($"+{i,-5}: "); }
            sb.Append(b[(int)s + i].ToString("X2")).Append(' ');
        }
        Console.WriteLine(sb.ToString());
        var ri = RendererParser.Parse(b, s, e, cid);
        Console.WriteLine($"prefix: err={ri.Error} materials={ri.Materials.Count} parseEnd=+{ri.ParseEnd - s}");
        if (ri.Error != null) return;
        var ti = SkinnedTailParser.Parse(b, ri.ParseEnd, e);
        Console.WriteLine($"tail:   err={ti.Error} quality={ti.Quality} updateWhenOffscreen={ti.UpdateWhenOffscreen} " +
                          $"skinnedMotionVectors={ti.SkinnedMotionVectors} mesh=({ti.Mesh.FileId},{ti.Mesh.PathId}) " +
                          $"bones={ti.Bones.Count} blendShapeWeights={ti.BlendShapeWeights.Length} " +
                          $"rootBone=({ti.RootBone.FileId},{ti.RootBone.PathId}) " +
                          $"aabbCenter=({ti.AabbCenter[0]},{ti.AabbCenter[1]},{ti.AabbCenter[2]}) " +
                          $"aabbExtent=({ti.AabbExtent[0]},{ti.AabbExtent[1]},{ti.AabbExtent[2]}) " +
                          $"dirtyAABB={ti.DirtyAABB} parseEnd=+{ti.ParseEnd - s} slop={e - ti.ParseEnd}");
    }
}
