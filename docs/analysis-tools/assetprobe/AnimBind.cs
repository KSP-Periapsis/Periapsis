// animbind <file> <rootGoPathId> [v]: one figure prefab (doc 30). Skinned renderers (mesh, bones, bind poses,
// skin channels) and every clip its Animation components reference, with every curve path resolved against
// the prefab's own Transform hierarchy -- an oracle independent of the clip byte parse.
static class AnimBindMode
{
    static long SkinVerts, SkinBadIdx, SkinBadSum;
    public static void Run(string[] files, string which, long rootGo, bool verbose)
    {
        var f = files.First(x => Path.GetFileName(x).Equals(which, StringComparison.OrdinalIgnoreCase));
        var m = KscProbe.Load(f)!;
        long D = m.PF.H.DataOffset;
        var pathOfTr = new Dictionary<long, string>();
        var nodes = new List<(long go, long tr, string path)>();
        string NameOfTr(long tr) => m.Tr.TryGetValue(tr, out var t) && m.Go.TryGetValue(t.GameObject.PathId, out var g) ? g.Name : "?";
        void Walk(long tr, string path)
        {
            if (!m.Tr.TryGetValue(tr, out var t) || !m.Go.ContainsKey(t.GameObject.PathId)) return;
            pathOfTr[tr] = path; nodes.Add((t.GameObject.PathId, tr, path));
            foreach (var c in t.Children)
                if (c.FileId == 0) Walk(c.PathId, path.Length == 0 ? NameOfTr(c.PathId) : path + "/" + NameOfTr(c.PathId));
        }
        Walk(m.TrOfGo[rootGo], "");
        Console.WriteLine($"root \"{m.Go[rootGo].Name}\" ({which} pathId={rootGo}): {nodes.Count} nodes");
        var boneTrs = new HashSet<long>();
        int ClassOf(long pid) => m.ByPathId.TryGetValue(pid, out var o) && o.TypeId >= 0 ? m.PF.Types[o.TypeId].ClassId : -1;

        foreach (var (go, tr, path) in nodes)
            foreach (var c in m.Go[go].Components)
            {
                if (c.FileId != 0) continue;
                int cid = ClassOf(c.PathId);
                if (cid != 137 && cid != 33) continue;
                var o = m.ByPathId[c.PathId]; long s = D + o.ByteOffset, e = s + o.ByteSize;
                ComponentRef meshRef; string extra;
                if (cid == 137)
                {
                    var ri = RendererParser.Parse(m.B, s, e, 137);
                    var ti = SkinnedTailParser.Parse(m.B, ri.ParseEnd, e);
                    meshRef = ti.Mesh;
                    int inTree = ti.Bones.Count(bn => bn.FileId == 0 && pathOfTr.ContainsKey(bn.PathId));
                    foreach (var bn in ti.Bones) if (bn.FileId == 0) boneTrs.Add(bn.PathId);
                    string rb = ti.RootBone.FileId == 0 && pathOfTr.TryGetValue(ti.RootBone.PathId, out var rp) ? rp : "<none>";
                    extra = $"SMR slop={e - ti.ParseEnd} bones={ti.Bones.Count} inTree={inTree} rootBone=\"{rb}\" bsw={ti.BlendShapeWeights.Length}";
                }
                else { meshRef = new ComponentRef { FileId = BitConverter.ToInt32(m.B, (int)s + 12), PathId = BitConverter.ToInt64(m.B, (int)s + 16) }; extra = "MeshFilter"; }
                string mdesc = $"<mesh fileId={meshRef.FileId} pathId={meshRef.PathId}>";
                if (meshRef.FileId == 0 && m.ByPathId.TryGetValue(meshRef.PathId, out var mo))
                {
                    long ms = D + mo.ByteOffset;
                    var mi = MeshParser.Parse(m.B, ms, ms + mo.ByteSize);
                    var ch = string.Join(",", mi.Channels.Select((x, i) => (x, i)).Where(p => p.x.Dimension > 0)
                        .Select(p => $"{MeshMode.ChannelName(p.i)}:{MeshMode.FormatName(p.x.Format)}x{p.x.Dimension}@s{p.x.Stream}"));
                    long tris = mi.SubMeshes.Sum(sm => (long)sm.IndexCount) / 3;
                    string skin = "";
                    if (cid == 137 && !mi.Streamed && mi.VertexDataAt >= 0 && mi.Channels.Count > 13)
                    {
                        // Skin oracle: every BlendIndices value < the renderer's bone count, every weight set sums to 1.
                        var (strides, offs, _, ok) = MeshMode.Streams(mi);
                        var wc = mi.Channels[12]; var ic = mi.Channels[13];
                        int boneCount = mi.BindPoseCount;
                        long badIdx = 0, badSum = 0, unusedBones = 0; var used = new HashSet<uint>();
                        for (long v = 0; v < mi.VertexCount && ic.Dimension > 0; v++)
                        {
                            long ib = mi.VertexDataAt + offs[ic.Stream] + v * strides[ic.Stream] + ic.Offset;
                            float sum = 0; int dim = ic.Dimension;
                            for (int k = 0; k < dim; k++)
                            {
                                uint idx = BitConverter.ToUInt32(m.B, (int)(ib + 4 * k));
                                float w = wc.Dimension == 0 ? 1f : BitConverter.ToSingle(m.B, (int)(mi.VertexDataAt + offs[wc.Stream] + v * strides[wc.Stream] + wc.Offset + 4 * k));
                                if (w > 0) { if (idx >= boneCount) badIdx++; used.Add(idx); }
                                sum += w;
                            }
                            if (Math.Abs(sum - 1f) > 1e-3) badSum++;
                        }
                        unusedBones = boneCount - used.Count(u => u < boneCount);
                        skin = $" skin[idx>=bones:{badIdx} weightSum!=1:{badSum} bonesWithNoWeight:{unusedBones}]";
                        SkinVerts += mi.VertexCount; SkinBadIdx += badIdx; SkinBadSum += badSum;
                    }
                    mdesc = $"mesh=\"{mi.Name}\"({meshRef.PathId}) err={mi.Error ?? "-"} end={(mi.ParseEnd == ms + mo.ByteSize ? "exact" : "SLOP")} verts={mi.VertexCount} tris={tris} sub={mi.SubMeshes.Count} bindposes={mi.BindPoseCount} hashes={mi.BoneNameHashCount} bonesAABB={mi.BonesAabbCount} varW={mi.VariableBoneWeightCount} blendshapes={mi.BlendShapeShapeCount} streamed={mi.Streamed} ch=[{ch}]{skin}";
                }
                Console.WriteLine($"  {(path.Length == 0 ? "<root>" : path)}: {extra} {mdesc}");
            }
        Console.WriteLine($"distinct skin bones: {boneTrs.Count}; skin oracle over {SkinVerts} vertices: index>=boneCount {SkinBadIdx}, weight sum != 1 {SkinBadSum}");
        if (verbose) foreach (var bt in boneTrs.Select(x => pathOfTr.TryGetValue(x, out var p) ? p : "<outside>").OrderBy(x => x, StringComparer.Ordinal)) Console.WriteLine($"    bone: {bt}");

        int clipsTotal = 0, clipsExact = 0; long pathsTotal = 0, pathsResolved = 0, pathsOnBones = 0;
        var animated = new HashSet<string>();
        foreach (var (go, tr, path) in nodes)
            foreach (var c in m.Go[go].Components)
            {
                if (c.FileId != 0 || ClassOf(c.PathId) != 111) continue;
                var ao = m.ByPathId[c.PathId]; long s = D + ao.ByteOffset;
                var a = CrewFigure.ParseAnim(m.B, s, s + ao.ByteSize);
                var sub = new Dictionary<string, long>();
                foreach (var n in nodes)
                {
                    if (path.Length == 0) sub[n.path] = n.tr;
                    else if (n.path == path) sub[""] = n.tr;
                    else if (n.path.StartsWith(path + "/")) sub[n.path.Substring(path.Length + 1)] = n.tr;
                }
                string def = a.Default.FileId == 0 && m.ByPathId.TryGetValue(a.Default.PathId, out var dobj) ? CrewFigure.NameAt(m.B, D + dobj.ByteOffset, D + dobj.ByteOffset + dobj.ByteSize) : "<null>";
                Console.WriteLine($"\nAnimation on \"{(path.Length == 0 ? "<root>" : path)}\": clips={a.Clips.Count} default=\"{def}\" wrap={a.WrapMode} auto={a.PlayAuto} cull={a.Culling}");
                int idx = 0;
                foreach (var cr in a.Clips)
                {
                    idx++;
                    if (cr.FileId != 0 || cr.PathId == 0 || !m.ByPathId.TryGetValue(cr.PathId, out var co)) { Console.WriteLine($"  [{idx}] <null/ext fileId={cr.FileId} pathId={cr.PathId}>"); continue; }
                    long cs = D + co.ByteOffset;
                    var ci = ClipParser.Parse(m.B, cs, cs + co.ByteSize);
                    clipsTotal++; if (ci.Error == null) clipsExact++;
                    var paths = ci.Curves.Select(x => x.Path).Distinct().ToList();
                    int res = 0, onB = 0;
                    foreach (var p in paths) if (sub.TryGetValue(p, out var ptr)) { res++; if (boneTrs.Contains(ptr)) onB++; }
                    pathsTotal += paths.Count; pathsResolved += res; pathsOnBones += onB;
                    foreach (var p in paths) animated.Add(p);
                    var kinds = string.Join(" ", ci.Curves.GroupBy(x => x.Kind).Select(g => $"{g.Key}:{g.Count()}"));
                    int maxKeys = ci.Curves.Count == 0 ? 0 : ci.Curves.Max(x => x.Keys);
                    float t0 = ci.Curves.Count == 0 ? 0 : ci.Curves.Min(x => x.T0);
                    ulong h = 1469598103934665603UL;
                    foreach (var ch in string.Join("|", paths.OrderBy(x => x, StringComparer.Ordinal))) h = (h ^ ch) * 1099511628211UL;
                    string sig = paths.Count == 0 ? "-" : (h & 0xFFFF).ToString("x4");
                    Console.WriteLine($"  [{idx}] \"{ci.Name}\" pid={cr.PathId} {(ci.Error == null ? "exact" : "ERR " + ci.Error)} legacy={ci.Legacy} rate={ci.SampleRate} wrap={ci.WrapMode} loopTime={ci.LoopTime} t0={t0:0.####} len={ci.Length:0.####} maxKeys={maxKeys} [{kinds}] paths={paths.Count} resolved={res} onSkinBones={onB} pathset={sig} muscle={ci.MuscleClipSize} events={ci.Events}");
                    if (verbose) foreach (var x in ci.Curves.Where(x => x.Kind == "float" || x.Kind == "pptr")) Console.WriteLine($"        {x.Kind} curve path=\"{x.Path}\" attr=\"{x.Attr}\" keys={x.Keys}");
                    if (verbose) foreach (var p in paths.Where(p => !sub.ContainsKey(p))) Console.WriteLine($"        UNRESOLVED \"{p}\"");
                }
            }
        Console.WriteLine($"\nclips parsed: {clipsTotal}, exact: {clipsExact}; curve paths: {pathsTotal}, resolved in prefab: {pathsResolved}, on skin bones: {pathsOnBones}; distinct animated paths: {animated.Count}");
        if (verbose) foreach (var p in animated.OrderBy(x => x, StringComparer.Ordinal)) Console.WriteLine($"    animated: {p}");
    }
}
