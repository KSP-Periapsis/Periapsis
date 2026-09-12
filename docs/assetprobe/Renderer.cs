// Renderer / MeshRenderer (classId 23) field layout for Unity 2019.4.18f1, SerializedFile version 21.
//
// Why this mode exists: doc 14 SS7.12 located a m_Materials-looking PPtr by BLIND OFFSET SCAN at +68 in a
// MeshRenderer and SS7.17.5 states plainly that this is not a validated layout and is excluded from that
// section's 13,919-PPtr denominator. One scanned pointer is not a vector<PPtr<Material>>, and doc 20 SS10
// records facility meshes with 27 submeshes, so a renderer may carry up to 27 materials.
//
// Provenance: Renderer is a Unity *engine* class, so the field order below started as the public type-tree
// shape (AssetRipper/TypeTreeDumps, exact version match) -- the same starting-hypothesis category doc 14
// SS7.3/SS7.5/SS7.9 and doc 16 SS3.1 use, and nothing more than a hypothesis until the corpus confirms it
// here. No decompiled game code, and no AssetRipper *source*, was consulted.
//
// Three oracles, jointly -- because doc 20 SS8 records a layout that consumed bytes exactly on 2,155 of 2,156
// objects while being wrong by 20 bytes (the wrong region was all zeros), and doc 17 SS9 item 6 records a
// PPtr-shaped hit at the same offset in two files resolving to two unrelated objects:
//   1. class    -- every m_Materials entry must resolve, through doc 14 SS7.17's externals table where
//                  m_FileID != 0, to a classId 21 (Material) object.
//   2. cardinality -- the array length must agree with the sibling MeshFilter's mesh's own submesh count
//                  (doc 20 SS3). Two separately stored quantities in two different objects.
//   3. consumption -- exact byte consumption of the whole object against the object table's byteSize, as a
//                  slop histogram, never a tolerance. Plus an explicit emptiness census of every region the
//                  layout claims but cannot otherwise check, per doc 20 SS8's precedent.
using System.Text;

class RendererInfo
{
    public ComponentRef GameObject = new();
    public byte Enabled, CastShadows, ReceiveShadows, DynamicOccludee, MotionVectors,
                LightProbeUsage, ReflectionProbeUsage, RayTracingMode;
    public uint RenderingLayerMask;
    public int RendererPriority;
    public ushort LightmapIndex, LightmapIndexDynamic;
    public float[] LightmapTilingOffset = new float[4];
    public float[] LightmapTilingOffsetDynamic = new float[4];
    public long MaterialsCountAt = -1;      // absolute offset of m_Materials.size
    public long MaterialsFirstAt = -1;      // absolute offset of m_Materials[0]
    public List<ComponentRef> Materials = new();
    public ushort StaticFirstSubMesh, StaticSubMeshCount;
    public ComponentRef StaticBatchRoot = new(), ProbeAnchor = new(), LightProbeVolumeOverride = new();
    public int SortingLayerID;
    public short SortingLayer, SortingOrder;
    public ComponentRef AdditionalVertexStreams = new();   // MeshRenderer (23) only; absent on 137
    public bool FlagsRegionZero, LightmapRegionZero, TailRegionZero;
    public long ParseEnd = -1;
    public string? Error;
}

static class RendererParser
{
    // Candidate layout under test (offsets are for a MeshRenderer, from the object's own start):
    //   +0    PPtr<GameObject> m_GameObject                        12
    //   +12   8 x byte  m_Enabled, m_CastShadows, m_ReceiveShadows, m_DynamicOccludee,
    //                   m_MotionVectors, m_LightProbeUsage, m_ReflectionProbeUsage, m_RayTracingMode
    //         align to 4 -- a no-op at this stride, and it is also why it does not matter for the offsets
    //         below whether this Unity build has 7 or 8 such bytes.
    //   +20   uint32 m_RenderingLayerMask
    //   +24   int32  m_RendererPriority
    //   +28   uint16 m_LightmapIndex ; uint16 m_LightmapIndexDynamic
    //   +32   Vector4f m_LightmapTilingOffset                      16
    //   +48   Vector4f m_LightmapTilingOffsetDynamic               16
    //   +64   int32  m_Materials.size
    //   +68   m_Materials.size x PPtr<Material>                    12 each   <-- SS7.12's blind-scan offset
    //         uint16 m_StaticBatchInfo.firstSubMesh ; uint16 m_StaticBatchInfo.subMeshCount
    //         PPtr<Transform>  m_StaticBatchRoot                   12
    //         PPtr<Transform>  m_ProbeAnchor                       12
    //         PPtr<GameObject> m_LightProbeVolumeOverride          12
    //         int32 m_SortingLayerID ; int16 m_SortingLayer ; int16 m_SortingOrder
    //         align to 4 -- no-op
    //         PPtr<Transform>  m_AdditionalVertexStreams           12   (classId 23 only)
    public static RendererInfo Parse(byte[] b, long objStart, long objEnd, int classId)
    {
        var r = new RendererInfo();
        try
        {
            var le = new LE(b, (int)objStart);
            int limit = (int)objEnd;
            bool Can(int n) => le.P + n <= limit;

            if (!Can(12)) { r.Error = "m_GameObject"; return r; }
            r.GameObject = new ComponentRef { FileId = le.I32(), PathId = le.I64() };

            if (!Can(8)) { r.Error = "flags"; return r; }
            int flagsAt = le.P;
            r.Enabled = le.U8(); r.CastShadows = le.U8(); r.ReceiveShadows = le.U8(); r.DynamicOccludee = le.U8();
            r.MotionVectors = le.U8(); r.LightProbeUsage = le.U8(); r.ReflectionProbeUsage = le.U8(); r.RayTracingMode = le.U8();
            Align(le, objStart);
            r.FlagsRegionZero = AllZero(b, flagsAt, le.P);

            if (!Can(12)) { r.Error = "layermask/priority/lightmapindex"; return r; }
            r.RenderingLayerMask = le.U32();
            r.RendererPriority = le.I32();
            r.LightmapIndex = (ushort)le.I16();
            r.LightmapIndexDynamic = (ushort)le.I16();

            if (!Can(32)) { r.Error = "lightmap-tiling"; return r; }
            int lmAt = le.P;
            for (int i = 0; i < 4; i++) { r.LightmapTilingOffset[i] = BitConverter.ToSingle(b, le.P); le.P += 4; }
            for (int i = 0; i < 4; i++) { r.LightmapTilingOffsetDynamic[i] = BitConverter.ToSingle(b, le.P); le.P += 4; }
            r.LightmapRegionZero = AllZero(b, lmAt, le.P);

            if (!Can(4)) { r.Error = "materials-count"; return r; }
            r.MaterialsCountAt = le.P;
            int n = le.I32();
            // A plausibility gate, not a tolerance: doc 20 SS10's largest facility mesh has 27 submeshes, so a
            // four-figure count here is a misread, not a renderer.
            if (n < 0 || (long)n * 12 > limit - le.P) { r.Error = "materials-len"; return r; }
            r.MaterialsFirstAt = le.P;
            for (int i = 0; i < n; i++) r.Materials.Add(new ComponentRef { FileId = le.I32(), PathId = le.I64() });

            int tailAt = le.P;
            if (!Can(4)) { r.Error = "staticbatchinfo"; return r; }
            r.StaticFirstSubMesh = (ushort)le.I16();
            r.StaticSubMeshCount = (ushort)le.I16();
            if (!Can(36)) { r.Error = "batchroot/probeanchor/lpvo"; return r; }
            r.StaticBatchRoot = new ComponentRef { FileId = le.I32(), PathId = le.I64() };
            r.ProbeAnchor = new ComponentRef { FileId = le.I32(), PathId = le.I64() };
            r.LightProbeVolumeOverride = new ComponentRef { FileId = le.I32(), PathId = le.I64() };
            if (!Can(8)) { r.Error = "sorting"; return r; }
            r.SortingLayerID = le.I32();
            r.SortingLayer = le.I16();
            r.SortingOrder = le.I16();
            Align(le, objStart);
            if (classId == 23)
            {
                if (!Can(12)) { r.Error = "additionalvertexstreams"; return r; }
                r.AdditionalVertexStreams = new ComponentRef { FileId = le.I32(), PathId = le.I64() };
            }
            r.TailRegionZero = AllZero(b, tailAt, le.P);
            r.ParseEnd = le.P;
        }
        catch (Exception ex) { r.Error = ex.GetType().Name; }
        return r;
    }

    static void Align(LE le, long objStart)
    {
        int rel = (int)(le.P - objStart);
        int rem = rel % 4;
        if (rem != 0) le.P += 4 - rem;
    }

    static bool AllZero(byte[] b, int from, int to)
    {
        for (int i = from; i < to && i < b.Length; i++) if (b[i] != 0) return false;
        return true;
    }
}

static class RendererMode
{
    // ---- shared cross-file machinery -----------------------------------------------------------------
    // Resolution of an m_FileID != 0 reference goes through doc 14 SS7.17's externals table, 1-based, using
    // the same helpers ExternalsMode already uses -- nothing is re-derived here.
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

        // Returns (targetFile, objectEntry) for a PPtr, or (null, null) when it cannot be resolved.
        public (FileIndex? fi, ObjEntry? obj) Resolve(FileIndex self, int fileId, long pathId)
        {
            if (pathId == 0) return (null, null);
            FileIndex? target = self;
            if (fileId != 0)
            {
                int i = fileId - 1;                        // doc 14 SS7.17.2: 1-based
                if (i < 0 || i >= self.Externals.Count) return (null, null);
                var p = ExternalsMode.ResolveExternalPath(DataDir, self.Externals[i].PathName);
                if (p == null || !Index.TryGetValue(p, out target)) return (null, null);
            }
            if (target == null || !target.ByPathId.TryGetValue(pathId, out var o)) return (null, null);
            return (target, o);
        }
    }

    // Submesh count of a Mesh object, read with doc 20 SS2's validated layout. For an in-file mesh the whole
    // file is already in memory; for a cross-file one only that object's own span is read.
    static readonly Dictionary<string, byte[]> SpanCache = new();

    static int SubMeshCountOf(FileIndex fi, ObjEntry o, byte[]? selfBytes, uint selfDataOffset)
    {
        try
        {
            if (selfBytes != null)
            {
                long s = selfDataOffset + o.ByteOffset;
                var mi = MeshParser.Parse(selfBytes, s, s + o.ByteSize);
                return mi.Error != null ? -1 : mi.SubMeshes.Count;
            }
            string key = fi.Path + "#" + o.PathId;
            if (!SpanCache.TryGetValue(key, out var buf))
            {
                buf = new byte[o.ByteSize];
                using var fs = File.OpenRead(fi.Path);
                fs.Seek(fi.DataOffset + o.ByteOffset, SeekOrigin.Begin);
                int got = 0;
                while (got < buf.Length) { int k = fs.Read(buf, got, buf.Length - got); if (k <= 0) break; got += k; }
                SpanCache[key] = buf;
            }
            var m2 = MeshParser.Parse(buf, 0, buf.Length);
            return m2.Error != null ? -1 : m2.SubMeshes.Count;
        }
        catch { return -1; }
    }

    class Tally
    {
        public long Objects, ParseOk, Slop0;
        public Dictionary<long, long> SlopHist = new();
        public Dictionary<string, long> Errors = new();
        public Dictionary<int, long> MatCountHist = new();
        public long MatTotal, MatNull, MatInternal, MatExternal, MatResolved, MatIsMaterial;
        public List<string> NotMaterial = new();
        public List<string> Unresolved = new();
        public long FlagsZero, LightmapZero, TailZero;
        public Dictionary<string, long> StaticBatch = new();
        // joint cardinality check
        public long JointChecked, JointAgree, JointMatFewer, JointMatMore, NoFilterSibling, MeshUnreadable, NoOwner;
        public List<string> JointExceptions = new();
        // static-batch window rule: when m_StaticBatchInfo.subMeshCount != 0 the renderer draws only
        // submeshes [firstSubMesh, firstSubMesh + subMeshCount) of a shared, batched mesh.
        public long Batched, BatchedCountMatches, BatchedWindowInRange;
        public long Unbatched, UnbatchedAgree;
        public List<string> WindowExceptions = new();
        public Dictionary<string, long> NoFilterOwnerShape = new();
        public Dictionary<string, List<string>> NoFilterExamples = new();
        public Dictionary<string, long> MeshUnreadableWhy = new();
        public long AvsNonNull, ProbeAnchorNonNull, BatchRootNonNull, LpvoNonNull, SortingNonZero, PriorityNonZero;
        public Dictionary<uint, long> LayerMaskHist = new();
        public Dictionary<int, long> LightmapIdxHist = new();
    }

    static void Bump<T>(Dictionary<T, long> d, T k) where T : notnull => d[k] = d.TryGetValue(k, out var v) ? v + 1 : 1;

    // Scan one file's renderers of the given classId, optionally restricted to a set of GameObject pathIds.
    static void ScanFile(string f, Resolver res, Tally t, int classId, HashSet<long>? onlyOwners, bool listExceptions)
    {
        var b = File.ReadAllBytes(f);
        var pf = SerializedFileParser.Parse(b);
        if (pf.Error != null) return;
        var self = res.Index[Path.GetFullPath(f)];
        var byPathId = pf.Objects.ToDictionary(o => o.PathId);

        // owner GameObject -> its component list, for the sibling MeshFilter lookup (doc 14 SS7.5)
        var goComponents = new Dictionary<long, (string name, List<ComponentRef> comps)>();
        foreach (var o in pf.Objects)
        {
            if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 1) continue;
            long s = pf.H.DataOffset + o.ByteOffset;
            var g = GameObjectParser.Parse(b, s, s + o.ByteSize);
            if (g.Error == null) goComponents[o.PathId] = (g.Name, g.Components);
        }

        foreach (var o in pf.Objects)
        {
            if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != classId) continue;
            long s = pf.H.DataOffset + o.ByteOffset, e = s + o.ByteSize;
            var ri = RendererParser.Parse(b, s, e, classId);
            t.Objects++;
            if (onlyOwners != null && (ri.GameObject.FileId != 0 || !onlyOwners.Contains(ri.GameObject.PathId))) { t.Objects--; continue; }
            if (ri.Error != null) { Bump(t.Errors, ri.Error); continue; }
            t.ParseOk++;
            long slop = e - ri.ParseEnd;
            Bump(t.SlopHist, slop);
            if (slop == 0) t.Slop0++;
            if (ri.FlagsRegionZero) t.FlagsZero++;
            if (ri.LightmapRegionZero) t.LightmapZero++;
            if (ri.TailRegionZero) t.TailZero++;
            Bump(t.StaticBatch, $"{ri.StaticFirstSubMesh}/{ri.StaticSubMeshCount}");
            Bump(t.MatCountHist, ri.Materials.Count);
            Bump(t.LayerMaskHist, ri.RenderingLayerMask);
            Bump(t.LightmapIdxHist, ri.LightmapIndex);
            if (ri.AdditionalVertexStreams.PathId != 0 || ri.AdditionalVertexStreams.FileId != 0) t.AvsNonNull++;
            if (ri.ProbeAnchor.PathId != 0) t.ProbeAnchorNonNull++;
            if (ri.StaticBatchRoot.PathId != 0) t.BatchRootNonNull++;
            if (ri.LightProbeVolumeOverride.PathId != 0) t.LpvoNonNull++;
            if (ri.SortingLayerID != 0 || ri.SortingLayer != 0 || ri.SortingOrder != 0) t.SortingNonZero++;
            if (ri.RendererPriority != 0) t.PriorityNonZero++;

            // --- oracle 1: every entry must be a Material (classId 21)
            foreach (var m in ri.Materials)
            {
                t.MatTotal++;
                if (m.FileId == 0 && m.PathId == 0) { t.MatNull++; continue; }
                if (m.FileId == 0) t.MatInternal++; else t.MatExternal++;
                var (tf, to) = res.Resolve(self, m.FileId, m.PathId);
                if (to == null || tf == null)
                {
                    if (t.Unresolved.Count < 40) t.Unresolved.Add($"{Path.GetFileName(f)} renderer pathId={o.PathId} -> fileId={m.FileId} pathId={m.PathId}");
                    continue;
                }
                t.MatResolved++;
                int cid = tf.ClassOf(to);
                if (cid == 21) t.MatIsMaterial++;
                else if (t.NotMaterial.Count < 40)
                    t.NotMaterial.Add($"{Path.GetFileName(f)} renderer pathId={o.PathId} -> {tf.Name} pathId={m.PathId} classId={cid}");
            }

            // --- oracle 2: array length vs the sibling MeshFilter's mesh's submesh count (doc 20 SS3)
            if (ri.GameObject.FileId != 0 || !goComponents.TryGetValue(ri.GameObject.PathId, out var owner)) { t.NoOwner++; continue; }
            ObjEntry? filterObj = null;
            foreach (var c in owner.comps)
            {
                if (c.FileId != 0 || !byPathId.TryGetValue(c.PathId, out var co)) continue;
                if (co.TypeId >= 0 && co.TypeId < pf.Types.Count && pf.Types[co.TypeId].ClassId == 33) { filterObj = co; break; }
            }
            if (filterObj == null)
            {
                t.NoFilterSibling++;
                string shape = string.Join("+", ComponentClasses(owner.comps, byPathId, pf).Distinct().OrderBy(x => x));
                Bump(t.NoFilterOwnerShape, shape);
                if (!t.NoFilterExamples.TryGetValue(shape, out var exs)) t.NoFilterExamples[shape] = exs = new List<string>();
                if (exs.Count < 3) exs.Add($"{Path.GetFileName(f)} rendererPathId={o.PathId} node=\"{owner.name}\"");
                continue;
            }
            long fs2 = pf.H.DataOffset + filterObj.ByteOffset;
            if (filterObj.ByteSize < 24) { t.MeshUnreadable++; Bump(t.MeshUnreadableWhy, "filter-too-short"); continue; }
            int meshFileId = BitConverter.ToInt32(b, (int)fs2 + 12);
            long meshPathId = BitConverter.ToInt64(b, (int)fs2 + 16);
            if (meshFileId == 0 && meshPathId == 0) { t.MeshUnreadable++; Bump(t.MeshUnreadableWhy, "m_Mesh-null"); continue; }
            var (mf, mo) = res.Resolve(self, meshFileId, meshPathId);
            if (mo == null || mf == null) { t.MeshUnreadable++; Bump(t.MeshUnreadableWhy, "m_Mesh-unresolvable"); continue; }
            if (mf.ClassOf(mo) != 43) { t.MeshUnreadable++; Bump(t.MeshUnreadableWhy, "m_Mesh-not-classId-43"); continue; }
            bool inFile = meshFileId == 0;
            int subs = SubMeshCountOf(mf, mo, inFile ? b : null, pf.H.DataOffset);
            if (subs < 0) { t.MeshUnreadable++; Bump(t.MeshUnreadableWhy, "mesh-parse-failed"); continue; }
            t.JointChecked++;
            if (ri.Materials.Count >= 17)
                Console.WriteLine($"    HIGH-N {Path.GetFileName(f)} rendererPathId={o.PathId} node=\"{owner.name}\" materials={ri.Materials.Count} mesh=\"{(inFile ? MeshNameOf(b, pf.H.DataOffset, mo) : mf.Name + "#" + meshPathId)}\" submeshes={subs}");
            if (subs == ri.Materials.Count) t.JointAgree++;
            else
            {
                if (ri.Materials.Count < subs) t.JointMatFewer++; else t.JointMatMore++;
                if (listExceptions)
                    t.JointExceptions.Add($"{Path.GetFileName(f),-24} renderer pathId={o.PathId,-8} node=\"{owner.name}\" " +
                                          $"materials={ri.Materials.Count} submeshes={subs} " +
                                          $"mesh={mf.Name}#{meshPathId} staticBatch={ri.StaticFirstSubMesh}/{ri.StaticSubMeshCount}");
            }

            // --- the index -> submesh rule under test: when m_StaticBatchInfo.subMeshCount != 0 the renderer
            // owns only the window [firstSubMesh, firstSubMesh + subMeshCount) of a shared batched mesh, so
            // the array length must equal subMeshCount, NOT the mesh's total. Two falsifiable predictions.
            if (ri.StaticSubMeshCount != 0)
            {
                t.Batched++;
                if (ri.StaticSubMeshCount == ri.Materials.Count) t.BatchedCountMatches++;
                else if (t.WindowExceptions.Count < 40)
                    t.WindowExceptions.Add($"COUNT {Path.GetFileName(f)} pathId={o.PathId} node=\"{owner.name}\" " +
                                           $"materials={ri.Materials.Count} window={ri.StaticFirstSubMesh}/{ri.StaticSubMeshCount} meshSubs={subs}");
                if (ri.StaticFirstSubMesh + ri.StaticSubMeshCount <= subs) t.BatchedWindowInRange++;
                else if (t.WindowExceptions.Count < 40)
                    t.WindowExceptions.Add($"RANGE {Path.GetFileName(f)} pathId={o.PathId} node=\"{owner.name}\" " +
                                           $"window={ri.StaticFirstSubMesh}/{ri.StaticSubMeshCount} meshSubs={subs}");
            }
            else
            {
                t.Unbatched++;
                if (subs == ri.Materials.Count) t.UnbatchedAgree++;
            }
        }
    }

    static string MeshNameOf(byte[] b, uint dataOffset, ObjEntry o)
    {
        long s = dataOffset + o.ByteOffset;
        int len = BitConverter.ToInt32(b, (int)s);
        if (len <= 0 || len > 255) return "?";
        return System.Text.Encoding.ASCII.GetString(b, (int)s + 4, len);
    }

    static void Report(string title, Tally t, int classId)
    {
        Console.WriteLine($"\n===== {title} (classId {classId}) =====");
        Console.WriteLine($"objects found                                   : {t.Objects}");
        Console.WriteLine($"parsed without a structural decode error        : {t.ParseOk} of {t.Objects}");
        Console.WriteLine($"parse lands EXACTLY on the object's own end     : {t.Slop0} of {t.ParseOk}");
        Console.WriteLine("slop histogram (objEnd - parseEnd), all buckets  :");
        foreach (var kv in t.SlopHist.OrderBy(x => x.Key)) Console.WriteLine($"    slop={kv.Key,-6} x{kv.Value}");
        if (t.Errors.Count > 0) { Console.WriteLine("parse errors:"); foreach (var kv in t.Errors.OrderByDescending(x => x.Value)) Console.WriteLine($"    {kv.Key} x{kv.Value}"); }

        Console.WriteLine($"\n-- oracle 1: m_Materials entries resolve to classId 21 --");
        Console.WriteLine($"m_Materials entries total                       : {t.MatTotal}");
        Console.WriteLine($"    null ({{0,0}})                               : {t.MatNull}");
        Console.WriteLine($"    in-file (m_FileID == 0)                     : {t.MatInternal}");
        Console.WriteLine($"    cross-file (m_FileID != 0)                  : {t.MatExternal}");
        Console.WriteLine($"non-null entries resolving to a real object     : {t.MatResolved} of {t.MatTotal - t.MatNull}");
        Console.WriteLine($"    of those, target classId == 21 (Material)   : {t.MatIsMaterial} of {t.MatResolved}");
        foreach (var s in t.NotMaterial) Console.WriteLine($"    NOT-A-MATERIAL {s}");
        foreach (var s in t.Unresolved) Console.WriteLine($"    UNRESOLVED     {s}");

        Console.WriteLine($"\n-- oracle 2: array length vs sibling MeshFilter's mesh submesh count --");
        Console.WriteLine($"renderers with a resolvable sibling mesh        : {t.JointChecked}");
        Console.WriteLine($"    materials count == submesh count            : {t.JointAgree} of {t.JointChecked}");
        Console.WriteLine($"    fewer materials than submeshes              : {t.JointMatFewer}");
        Console.WriteLine($"    more materials than submeshes               : {t.JointMatMore}");
        Console.WriteLine($"not checkable: no owner GameObject              : {t.NoOwner}");
        Console.WriteLine($"not checkable: owner has no MeshFilter sibling  : {t.NoFilterSibling}");
        Console.WriteLine($"not checkable: mesh missing/unreadable          : {t.MeshUnreadable}");
        Console.WriteLine($"  breakdown of 'no MeshFilter sibling' by the owner's component classes:");
        foreach (var kv in t.NoFilterOwnerShape.OrderByDescending(x => x.Value).Take(12))
        {
            Console.WriteLine($"    {kv.Value,6}  {kv.Key}");
            if (t.NoFilterExamples.TryGetValue(kv.Key, out var exs)) foreach (var ex in exs) Console.WriteLine($"              e.g. {ex}");
        }
        Console.WriteLine($"  breakdown of 'mesh missing/unreadable':");
        foreach (var kv in t.MeshUnreadableWhy.OrderByDescending(x => x.Value)) Console.WriteLine($"    {kv.Value,6}  {kv.Key}");

        Console.WriteLine($"\n-- the index -> submesh rule: m_StaticBatchInfo as the submesh window --");
        Console.WriteLine($"renderers with m_StaticBatchInfo.subMeshCount != 0 : {t.Batched}");
        Console.WriteLine($"    m_Materials.size == subMeshCount               : {t.BatchedCountMatches} of {t.Batched}");
        Console.WriteLine($"    firstSubMesh + subMeshCount <= mesh submeshes  : {t.BatchedWindowInRange} of {t.Batched}");
        Console.WriteLine($"renderers with subMeshCount == 0 (unbatched)       : {t.Unbatched}");
        Console.WriteLine($"    m_Materials.size == mesh's own submesh count   : {t.UnbatchedAgree} of {t.Unbatched}");
        foreach (var s in t.WindowExceptions) Console.WriteLine($"    {s}");

        if (t.JointExceptions.Count > 0)
        {
            Console.WriteLine($"every cardinality exception, individually ({t.JointExceptions.Count}):");
            foreach (var s in t.JointExceptions) Console.WriteLine($"    {s}");
        }

        Console.WriteLine($"\n-- oracle 3: emptiness census of regions the layout claims (doc 20 SS8 precedent) --");
        Console.WriteLine($"objects whose 8 flag bytes are ALL zero         : {t.FlagsZero} of {t.ParseOk}");
        Console.WriteLine($"objects whose 32 lightmap-tiling bytes are zero : {t.LightmapZero} of {t.ParseOk}");
        Console.WriteLine($"objects whose whole post-materials tail is zero : {t.TailZero} of {t.ParseOk}");
        Console.WriteLine($"m_AdditionalVertexStreams non-null              : {t.AvsNonNull} of {t.ParseOk}");
        Console.WriteLine($"m_ProbeAnchor non-null                          : {t.ProbeAnchorNonNull} of {t.ParseOk}");
        Console.WriteLine($"m_StaticBatchRoot non-null                      : {t.BatchRootNonNull} of {t.ParseOk}");
        Console.WriteLine($"m_LightProbeVolumeOverride non-null             : {t.LpvoNonNull} of {t.ParseOk}");
        Console.WriteLine($"sorting fields non-zero                         : {t.SortingNonZero} of {t.ParseOk}");
        Console.WriteLine($"m_RendererPriority non-zero                     : {t.PriorityNonZero} of {t.ParseOk}");

        Console.WriteLine($"\nm_Materials.size histogram (count -> renderers):");
        foreach (var kv in t.MatCountHist.OrderBy(x => x.Key)) Console.WriteLine($"    n={kv.Key,-4} x{kv.Value}");
        Console.WriteLine($"m_StaticBatchInfo (firstSubMesh/subMeshCount), top 12:");
        foreach (var kv in t.StaticBatch.OrderByDescending(x => x.Value).Take(12)) Console.WriteLine($"    {kv.Key,-12} x{kv.Value}");
        Console.WriteLine($"m_RenderingLayerMask, top 6:");
        foreach (var kv in t.LayerMaskHist.OrderByDescending(x => x.Value).Take(6)) Console.WriteLine($"    {kv.Key,-12} x{kv.Value}");
        Console.WriteLine($"m_LightmapIndex, top 6:");
        foreach (var kv in t.LightmapIdxHist.OrderByDescending(x => x.Value).Take(6)) Console.WriteLine($"    {kv.Key,-12} x{kv.Value}");
    }

    // ---- mode: renderer -- whole corpus ----------------------------------------------------------------

    public static void Run(string[] files, int classId)
    {
        var res = Resolver.Build(files);
        var t = new Tally();
        foreach (var f in files.OrderBy(x => x)) ScanFile(f, res, t, classId, null, listExceptions: true);
        Report($"whole corpus, {files.Length} files", t, classId);
    }

    // ---- mode: rendererksc -- the facility cohort, plus the MeshFilter/MeshRenderer accounting -----------

    public static void Ksc(string[] files, string which, string pattern)
    {
        var res = Resolver.Build(files);
        var f = files.First(x => Path.GetFileName(x).Equals(which, StringComparison.OrdinalIgnoreCase));
        var b = File.ReadAllBytes(f);
        var pf = SerializedFileParser.Parse(b);
        var byPathId = pf.Objects.ToDictionary(o => o.PathId);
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
        var cohort = new HashSet<long>();                 // every descendant GameObject pathId
        int roots = 0;
        void Walk(long trPathId)
        {
            if (!tr.TryGetValue(trPathId, out var x)) return;
            if (x.GameObject.FileId != 0 || !go.ContainsKey(x.GameObject.PathId)) return;
            cohort.Add(x.GameObject.PathId);
            foreach (var c in x.Children) if (c.FileId == 0) Walk(c.PathId);
        }
        foreach (var (pid, g) in go.OrderBy(x => x.Value.Name, StringComparer.Ordinal))
        {
            if (!rx.IsMatch(g.Name)) continue;
            if (!trOfGo.TryGetValue(pid, out var tp) || !tr.TryGetValue(tp, out var rt)) continue;
            if (!(rt.Father.FileId == 0 && rt.Father.PathId == 0)) continue;   // scene roots only (doc 17 SS5.2)
            roots++;
            Walk(tp);
        }
        Console.WriteLine($"facility cohort: roots matching /{pattern}/ in {which} that are scene roots = {roots}");
        Console.WriteLine($"descendant GameObjects in the cohort = {cohort.Count}");

        // ---- the 616 / 603 accounting (doc 17 SS8.3), node by node -------------------------------------
        int nFilter = 0, nRenderer = 0, nSkinned = 0, bothCount = 0;
        var filterOnly = new List<string>();
        var rendererOnly = new List<string>();
        foreach (var pid in cohort)
        {
            var g = go[pid];
            int filters = 0, renderers = 0, skinned = 0;
            foreach (var c in g.Components)
            {
                if (c.FileId != 0 || !byPathId.TryGetValue(c.PathId, out var co)) continue;
                if (co.TypeId < 0 || co.TypeId >= pf.Types.Count) continue;
                int cid = pf.Types[co.TypeId].ClassId;
                if (cid == 33) filters++;
                else if (cid == 23) renderers++;
                else if (cid == 137) skinned++;
            }
            nFilter += filters; nRenderer += renderers; nSkinned += skinned;
            if (filters > 0 && renderers > 0) bothCount++;
            if (filters > 0 && renderers == 0)
                filterOnly.Add($"\"{g.Name}\" goPathId={pid} layer={g.Layer} active={(g.IsActive ? 1 : 0)} " +
                               $"filters={filters} skinned={skinned} components=[{string.Join(",", ComponentClasses(g, byPathId, pf))}]");
            if (renderers > 0 && filters == 0)
                rendererOnly.Add($"\"{g.Name}\" goPathId={pid} layer={g.Layer} active={(g.IsActive ? 1 : 0)} " +
                                 $"renderers={renderers} components=[{string.Join(",", ComponentClasses(g, byPathId, pf))}]");
        }
        Console.WriteLine($"\n-- MeshFilter / MeshRenderer accounting across the cohort --");
        Console.WriteLine($"MeshFilter  (classId 33) components : {nFilter}");
        Console.WriteLine($"MeshRenderer(classId 23) components : {nRenderer}");
        Console.WriteLine($"SkinnedMeshRenderer (137)           : {nSkinned}");
        Console.WriteLine($"nodes carrying BOTH 33 and 23       : {bothCount}");
        Console.WriteLine($"nodes with a MeshFilter and NO MeshRenderer ({filterOnly.Count}):");
        foreach (var s in filterOnly.OrderBy(x => x)) Console.WriteLine($"    {s}");
        Console.WriteLine($"nodes with a MeshRenderer and NO MeshFilter ({rendererOnly.Count}):");
        foreach (var s in rendererOnly.OrderBy(x => x)) Console.WriteLine($"    {s}");
        Console.WriteLine($"check: 33-count - 23-count = {nFilter - nRenderer}; filterOnly - rendererOnly = {filterOnly.Count - rendererOnly.Count}");

        var t = new Tally();
        ScanFile(f, res, t, 23, cohort, listExceptions: true);
        Report($"facility cohort in {which}", t, 23);

        var ts = new Tally();
        ScanFile(f, res, ts, 137, cohort, listExceptions: true);
        Report($"facility cohort in {which}, SkinnedMeshRenderer", ts, 137);
    }

    static IEnumerable<string> ComponentClasses(GameObjectInfo g, Dictionary<long, ObjEntry> byPathId, ParsedFile pf)
        => ComponentClasses(g.Components, byPathId, pf);

    static IEnumerable<string> ComponentClasses(List<ComponentRef> comps, Dictionary<long, ObjEntry> byPathId, ParsedFile pf)
    {
        foreach (var c in comps)
        {
            if (c.FileId != 0) { yield return "<external>"; continue; }
            if (!byPathId.TryGetValue(c.PathId, out var co) || co.TypeId < 0 || co.TypeId >= pf.Types.Count) { yield return "?"; continue; }
            int cid = pf.Types[co.TypeId].ClassId;
            yield return Types.Known.TryGetValue(cid, out var n) ? n : cid.ToString();
        }
    }

    // ---- mode: rendererhex -- raw bytes of one renderer, for inspecting a disagreement -------------------

    public static void Hex(string[] files, string which, long pathId)
    {
        var f = files.First(x => Path.GetFileName(x).Equals(which, StringComparison.OrdinalIgnoreCase));
        var b = File.ReadAllBytes(f);
        var pf = SerializedFileParser.Parse(b);
        var o = pf.Objects.First(x => x.PathId == pathId);
        int cid = pf.Types[o.TypeId].ClassId;
        long s = pf.H.DataOffset + o.ByteOffset;
        Console.WriteLine($"{which} pathId={pathId} classId={cid} byteSize={o.ByteSize}");
        var sb = new StringBuilder();
        for (int i = 0; i < o.ByteSize; i++)
        {
            if (i % 16 == 0) { if (i != 0) sb.Append('\n'); sb.Append($"+{i,-5}: "); }
            sb.Append(b[(int)s + i].ToString("X2")).Append(' ');
        }
        Console.WriteLine(sb.ToString());
        var ri = RendererParser.Parse(b, s, s + o.ByteSize, cid);
        Console.WriteLine($"parse: err={ri.Error} materials={ri.Materials.Count} at +{ri.MaterialsCountAt - s} " +
                          $"parseEnd=+{ri.ParseEnd - s} slop={(s + o.ByteSize) - ri.ParseEnd} " +
                          $"staticBatch={ri.StaticFirstSubMesh}/{ri.StaticSubMeshCount}");
        foreach (var m in ri.Materials) Console.WriteLine($"    material fileId={m.FileId} pathId={m.PathId}");
    }
}
