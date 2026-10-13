// Instruments for doc 17 (ground-facility / launch-site scene data). Five small modes:
//
//   findgo    -- corpus-wide GameObject name search, one compact line per hit, with the parent's name.
//                `components` (doc 14 SS7.5) prints every component of every hit, which is far too verbose
//                for a broad name sweep; this is the cheap locator that precedes it.
//   subtree   -- full descendant walk of ONE GameObject identified by (file, pathId), printing each node's
//                m_LocalPosition/m_LocalScale and resolved component classes, and ending with an exhaustive
//                tally (nodes, classId histogram, distinct Mesh names). `walkchildren` (doc 14 SS7.10) matches
//                by name substring, cannot disambiguate the several same-named roots this corpus has, and
//                reports no positions and no tally -- all three are required here.
//   worldpos  -- composes the full TRS chain from a GameObject up to its scene root and prints the resulting
//                root-relative position, its magnitude, and the spherical coordinates that magnitude implies.
//                This is the mode that answers "where does a vessel spawn".
//   meshsizes -- Mesh objects in one file by name filter, with byteSize, to characterise building geometry.
//   subtreembs-- every MonoBehaviour in one subtree grouped by scriptId, with owning node names and sizes:
//                the per-building-data question, answered by recurrence rather than by decode.
using System.Text;

static class KscProbe
{
    internal class Maps
    {
        public byte[] B = Array.Empty<byte>();
        public ParsedFile PF = null!;
        public Dictionary<long, ObjEntry> ByPathId = new();
        public Dictionary<long, GameObjectInfo> Go = new();
        public Dictionary<long, TransformInfo> Tr = new();
        public Dictionary<long, long> TrOfGo = new();
        public Dictionary<long, long> OwnerGoOfComponent = new();
    }

    internal static Maps? Load(string f)
    {
        var b = File.ReadAllBytes(f);
        var pf = SerializedFileParser.Parse(b);
        if (pf.Error != null) return null;
        var m = new Maps { B = b, PF = pf };
        foreach (var o in pf.Objects) m.ByPathId[o.PathId] = o;
        foreach (var o in pf.Objects)
        {
            if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
            int cid = pf.Types[o.TypeId].ClassId;
            long s = pf.H.DataOffset + o.ByteOffset;
            if (cid == 1)
            {
                var g = GameObjectParser.Parse(b, s, s + o.ByteSize);
                if (g.Error != null) continue;
                m.Go[o.PathId] = g;
                foreach (var c in g.Components) if (c.FileId == 0) m.OwnerGoOfComponent[c.PathId] = o.PathId;
            }
            else if (cid == 4 || cid == 224)
            {
                var t = TransformParser.Parse(b, s, s + o.ByteSize);
                if (t.Error != null) continue;
                m.Tr[o.PathId] = t;
            }
        }
        foreach (var (tp, t) in m.Tr) if (t.GameObject.FileId == 0) m.TrOfGo[t.GameObject.PathId] = tp;
        return m;
    }

    static Maps? LoadOne(string[] files, string which)
    {
        var f = files.FirstOrDefault(x => Path.GetFileName(x).Equals(which, StringComparison.OrdinalIgnoreCase));
        if (f == null) { Console.Error.WriteLine($"no such file in corpus: {which}"); return null; }
        return Load(f);
    }

    static string ClassOf(Maps m, ObjEntry o)
    {
        var te = m.PF.Types[o.TypeId];
        return Types.Known.TryGetValue(te.ClassId, out var n) ? n : $"class{te.ClassId}";
    }

    static string ReadName(byte[] b, long start, long end)
    {
        if (start + 4 > end) return "";
        int len = BitConverter.ToInt32(b, (int)start);
        if (len < 0 || len > 256 || start + 4 + len > end) return "";
        return Encoding.ASCII.GetString(b, (int)start + 4, len);
    }

    // MeshFilter (classId 33) layout: PPtr m_GameObject, PPtr m_Mesh. Public Unity engine layout, same
    // provenance category as GameObject/Transform (doc 14 SS7.5/SS7.9); validated here by every resolved
    // m_Mesh landing on a real classId==43 object. Every non-resolving case is classified rather than
    // silently dropped -- the acceptance bar (04 SS3) needs the whole denominator accounted for.
    enum MeshRef { Ok, Null, External, Dangling, NotAMesh, BadFilter }

    static (MeshRef status, long pathId, string name) MeshOfFilter(Maps m, long filterPathId)
    {
        if (!m.ByPathId.TryGetValue(filterPathId, out var fo)) return (MeshRef.BadFilter, 0, "");
        long s = m.PF.H.DataOffset + fo.ByteOffset;
        if (fo.ByteSize < 24) return (MeshRef.BadFilter, 0, "");
        int fileId = BitConverter.ToInt32(m.B, (int)s + 12);
        long pid = BitConverter.ToInt64(m.B, (int)s + 16);
        if (fileId != 0) return (MeshRef.External, pid, $"fileId={fileId}");
        if (pid == 0) return (MeshRef.Null, 0, "");
        if (!m.ByPathId.TryGetValue(pid, out var mo)) return (MeshRef.Dangling, pid, "");
        if (mo.TypeId < 0 || mo.TypeId >= m.PF.Types.Count || m.PF.Types[mo.TypeId].ClassId != 43) return (MeshRef.NotAMesh, pid, "");
        long ms = m.PF.H.DataOffset + mo.ByteOffset;
        return (MeshRef.Ok, pid, ReadName(m.B, ms, ms + mo.ByteSize));
    }

    // ---------------------------------------------------------------- findgo

    public static void FindGo(string[] files, string needle, bool exact)
    {
        int hits = 0;
        foreach (var f in files)
        {
            var m = Load(f);
            if (m == null) continue;
            foreach (var (pid, g) in m.Go.OrderBy(x => x.Key))
            {
                bool match = exact ? g.Name.Equals(needle, StringComparison.Ordinal)
                                   : g.Name.Contains(needle, StringComparison.OrdinalIgnoreCase);
                if (!match) continue;
                hits++;
                string parent = "<root>";
                if (m.TrOfGo.TryGetValue(pid, out var tp) && m.Tr.TryGetValue(tp, out var t) &&
                    t.Father.FileId == 0 && t.Father.PathId != 0 &&
                    m.Tr.TryGetValue(t.Father.PathId, out var ft) && ft.GameObject.FileId == 0 &&
                    m.Go.TryGetValue(ft.GameObject.PathId, out var pg))
                    parent = pg.Name;
                int nkids = (m.TrOfGo.TryGetValue(pid, out var tp2) && m.Tr.TryGetValue(tp2, out var t2)) ? t2.Children.Count : -1;
                Console.WriteLine($"{Path.GetFileName(f),-24} pathId={pid,-8} layer={g.Layer,-3} active={(g.IsActive ? 1 : 0)} " +
                                  $"comps={g.Components.Count,-3} kids={nkids,-4} parent=\"{parent}\"  \"{g.Name}\"");
            }
        }
        Console.WriteLine($"\ntotal GameObjects matching {(exact ? "exactly" : "substring")} \"{needle}\": {hits}");
    }

    // ---------------------------------------------------------------- subtree

    public static void Subtree(string[] files, string which, long goPathId, int maxDepth)
    {
        var m = LoadOne(files, which);
        if (m == null) return;
        if (!m.Go.TryGetValue(goPathId, out var root)) { Console.Error.WriteLine($"pathId {goPathId} is not a GameObject in {which}"); return; }
        if (!m.TrOfGo.TryGetValue(goPathId, out var rootTr)) { Console.Error.WriteLine("root has no Transform"); return; }

        var classTally = new Dictionary<int, int>();
        var meshNames = new Dictionary<string, int>();
        var scriptTally = new Dictionary<string, int>();
        var meshStatus = new Dictionary<MeshRef, int>();
        int nodes = 0, maxSeen = 0, meshFilters = 0, meshResolved = 0;
        long meshBytes = 0;
        var meshSeen = new HashSet<long>();

        void Walk(long trPathId, int depth)
        {
            if (!m.Tr.TryGetValue(trPathId, out var t)) return;
            if (t.GameObject.FileId != 0 || !m.Go.TryGetValue(t.GameObject.PathId, out var g)) return;
            nodes++;
            if (depth > maxSeen) maxSeen = depth;
            var parts = new List<string>();
            foreach (var c in g.Components)
            {
                if (c.FileId != 0) { parts.Add("<external>"); continue; }
                if (!m.ByPathId.TryGetValue(c.PathId, out var co) || co.TypeId < 0 || co.TypeId >= m.PF.Types.Count) { parts.Add("?"); continue; }
                var te = m.PF.Types[co.TypeId];
                classTally[te.ClassId] = classTally.TryGetValue(te.ClassId, out var cc) ? cc + 1 : 1;
                string label = Types.Known.TryGetValue(te.ClassId, out var n) ? n : $"class{te.ClassId}";
                if (te.ClassId == 114 && te.ScriptId != null)
                {
                    string sid = BitConverter.ToString(te.ScriptId).Replace("-", "");
                    scriptTally[sid] = scriptTally.TryGetValue(sid, out var sc) ? sc + 1 : 1;
                    label += $"[{sid.Substring(0, 8)}..,{co.ByteSize}]";
                }
                if (te.ClassId == 33)
                {
                    meshFilters++;
                    var mesh = MeshOfFilter(m, c.PathId);
                    meshStatus[mesh.status] = meshStatus.TryGetValue(mesh.status, out var msc) ? msc + 1 : 1;
                    if (mesh.status == MeshRef.Ok)
                    {
                        meshResolved++;
                        label += $"->Mesh \"{mesh.name}\"";
                        meshNames[mesh.name] = meshNames.TryGetValue(mesh.name, out var mc) ? mc + 1 : 1;
                        if (meshSeen.Add(mesh.pathId) && m.ByPathId.TryGetValue(mesh.pathId, out var mo))
                            meshBytes += mo.ByteSize;
                    }
                    else label += $"->{mesh.status}(pathId={mesh.pathId}{(mesh.name.Length > 0 ? "," + mesh.name : "")})";
                }
                parts.Add(label);
            }
            string pos = $"p=({t.Pos[0]:G7},{t.Pos[1]:G7},{t.Pos[2]:G7})";
            string scl = (Math.Abs(t.Scale[0] - 1) > 1e-6 || Math.Abs(t.Scale[1] - 1) > 1e-6 || Math.Abs(t.Scale[2] - 1) > 1e-6)
                ? $" s=({t.Scale[0]:G4},{t.Scale[1]:G4},{t.Scale[2]:G4})" : "";
            Console.WriteLine($"{new string(' ', depth * 2)}\"{g.Name}\" L{g.Layer}{(g.IsActive ? "" : " INACTIVE")} {pos}{scl} :: {string.Join(", ", parts)}");
            if (depth >= maxDepth) return;
            foreach (var c in t.Children) if (c.FileId == 0) Walk(c.PathId, depth + 1);
        }

        Console.WriteLine($"== subtree of \"{root.Name}\" ({which} pathId={goPathId}) ==");
        Walk(rootTr, 0);

        Console.WriteLine($"\n-- tally --");
        Console.WriteLine($"descendant GameObjects (incl. root) : {nodes}");
        Console.WriteLine($"max depth reached                   : {maxSeen} (limit {maxDepth})");
        Console.WriteLine($"MeshFilter components               : {meshFilters}, of which m_Mesh resolves to a classId==43 Mesh: {meshResolved}");
        Console.WriteLine($"  m_Mesh disposition                : {string.Join(", ", meshStatus.OrderByDescending(x => x.Value).Select(kv => $"{kv.Key}={kv.Value}"))}");
        Console.WriteLine($"distinct Mesh objects referenced    : {meshSeen.Count}, total {meshBytes} bytes of Mesh object data");
        Console.WriteLine("\ncomponent classId histogram:");
        foreach (var kv in classTally.OrderByDescending(x => x.Value))
            Console.WriteLine($"  {kv.Key,-6} {(Types.Known.TryGetValue(kv.Key, out var n) ? n : "?"),-22} x{kv.Value}");
        Console.WriteLine($"\ndistinct MonoBehaviour scriptIds in subtree: {scriptTally.Count}");
        foreach (var kv in scriptTally.OrderByDescending(x => x.Value))
            Console.WriteLine($"  {kv.Key} x{kv.Value}");
        Console.WriteLine($"\ndistinct Mesh names: {meshNames.Count}");
        foreach (var kv in meshNames.OrderByDescending(x => x.Value).Take(60))
            Console.WriteLine($"  \"{kv.Key}\" x{kv.Value}");
    }

    // ---------------------------------------------------------------- worldpos

    static float[] QRot(float[] q, float[] v)
    {
        // v' = q * v * q^-1, expanded. q = (x,y,z,w) as Unity serialises it.
        float x = q[0], y = q[1], z = q[2], w = q[3];
        float vx = v[0], vy = v[1], vz = v[2];
        float tx = 2 * (y * vz - z * vy);
        float ty = 2 * (z * vx - x * vz);
        float tz = 2 * (x * vy - y * vx);
        return new[]
        {
            vx + w * tx + (y * tz - z * ty),
            vy + w * ty + (z * tx - x * tz),
            vz + w * tz + (x * ty - y * tx),
        };
    }

    public static void WorldPos(string[] files, string which, long goPathId)
    {
        var m = LoadOne(files, which);
        if (m == null) return;
        if (!m.Go.TryGetValue(goPathId, out var target)) { Console.Error.WriteLine("not a GameObject"); return; }

        // Collect the chain root-first.
        var chain = new List<(string name, TransformInfo t)>();
        long cur = goPathId;
        for (int i = 0; i < 64; i++)
        {
            if (!m.TrOfGo.TryGetValue(cur, out var tp) || !m.Tr.TryGetValue(tp, out var t)) break;
            m.Go.TryGetValue(cur, out var g);
            chain.Add((g?.Name ?? "?", t));
            if (t.Father.FileId != 0 || t.Father.PathId == 0) break;
            if (!m.Tr.TryGetValue(t.Father.PathId, out var ft) || ft.GameObject.FileId != 0) break;
            cur = ft.GameObject.PathId;
        }
        chain.Reverse();

        Console.WriteLine($"== TRS chain to \"{target.Name}\" ({which} pathId={goPathId}), root first ==");
        var acc = new float[3];
        var accRot = new[] { 0f, 0f, 0f, 1f };
        var accScale = new[] { 1f, 1f, 1f };
        foreach (var (name, t) in chain)
        {
            var scaled = new[] { t.Pos[0] * accScale[0], t.Pos[1] * accScale[1], t.Pos[2] * accScale[2] };
            var rotated = QRot(accRot, scaled);
            acc = new[] { acc[0] + rotated[0], acc[1] + rotated[1], acc[2] + rotated[2] };
            accRot = QMul(accRot, t.Rot);
            accScale = new[] { accScale[0] * t.Scale[0], accScale[1] * t.Scale[1], accScale[2] * t.Scale[2] };
            Console.WriteLine($"  \"{name,-34}\" localPos=({t.Pos[0],14:G9},{t.Pos[1],14:G9},{t.Pos[2],14:G9}) " +
                              $"localScale=({t.Scale[0]:G4},{t.Scale[1]:G4},{t.Scale[2]:G4}) rot=({t.Rot[0]:G5},{t.Rot[1]:G5},{t.Rot[2]:G5},{t.Rot[3]:G5})");
            Console.WriteLine($"     -> accumulated pos=({acc[0]:G9},{acc[1]:G9},{acc[2]:G9})  |pos|={Mag(acc):G10}");
        }

        double r = Mag(acc);
        Console.WriteLine($"\nroot-relative position : ({acc[0]:G10}, {acc[1]:G10}, {acc[2]:G10})");
        Console.WriteLine($"magnitude              : {r:G12}");
        // Two candidate up-axis conventions; report both rather than assume one.
        Report("Y-up (Unity default: lat from y, lon in x/z)", Math.Asin(acc[1] / r), Math.Atan2(acc[0], -acc[2]));
        Report("Z-up (lat from z, lon in x/y)", Math.Asin(acc[2] / r), Math.Atan2(acc[1], acc[0]));
    }

    static void Report(string label, double latRad, double lonRad)
    {
        double lat = latRad * 180.0 / Math.PI, lon = lonRad * 180.0 / Math.PI;
        Console.WriteLine($"  {label,-46} lat={lat,12:F6} deg  lon={lon,12:F6} deg");
    }

    static float[] QMul(float[] a, float[] b)
    {
        return new[]
        {
            a[3] * b[0] + a[0] * b[3] + a[1] * b[2] - a[2] * b[1],
            a[3] * b[1] - a[0] * b[2] + a[1] * b[3] + a[2] * b[0],
            a[3] * b[2] + a[0] * b[1] - a[1] * b[0] + a[2] * b[3],
            a[3] * b[3] - a[0] * b[0] - a[1] * b[1] - a[2] * b[2],
        };
    }

    static double Mag(float[] v) => Math.Sqrt((double)v[0] * v[0] + (double)v[1] * v[1] + (double)v[2] * v[2]);

    // ---------------------------------------------------------------- meshsizes

    public static void MeshSizes(string[] files, string which, string filter)
    {
        var m = LoadOne(files, which);
        if (m == null) return;
        var rows = new List<(string name, long pid, uint size)>();
        foreach (var o in m.PF.Objects)
        {
            if (o.TypeId < 0 || o.TypeId >= m.PF.Types.Count || m.PF.Types[o.TypeId].ClassId != 43) continue;
            long s = m.PF.H.DataOffset + o.ByteOffset;
            string n = ReadName(m.B, s, s + o.ByteSize);
            if (filter.Length > 0 && !n.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            rows.Add((n, o.PathId, o.ByteSize));
        }
        foreach (var r in rows.OrderByDescending(x => x.size))
            Console.WriteLine($"  pathId={r.pid,-8} byteSize={r.size,-10} \"{r.name}\"");
        Console.WriteLine($"\nMesh objects in {which} matching \"{filter}\": {rows.Count}, total {rows.Sum(x => (long)x.size)} bytes");
    }

    // ---------------------------------------------------------------- facilitymap

    // Single-pass facility -> upgrade-tier-prefab -> spawn-transform table. Doc 14 SS7.12 records that its first
    // draft was compiled by hand from several separate command outputs and got rows wrong; this mode exists so
    // the published table is emitted by one program run. For every instance of the given scriptId: name the
    // owning GameObject, blind-scan its payload for PPtrs (SS7.7's technique), keep those resolving to a
    // GameObject, and for each such prefab report its descendant count and any spawn-marker child with that
    // child's own position accumulated up to the prefab root.
    public static void FacilityMap(string[] files, string scriptIdHex)
    {
        var target = Convert.FromHexString(scriptIdHex);
        int instances = 0, prefabRefs = 0, withSpawn = 0;
        var tierCounts = new Dictionary<int, int>();
        foreach (var f in files)
        {
            var m = Load(f);
            if (m == null) continue;
            foreach (var o in m.PF.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= m.PF.Types.Count) continue;
                var te = m.PF.Types[o.TypeId];
                if (te.ClassId != 114 || te.ScriptId == null || !te.ScriptId.AsSpan().SequenceEqual(target)) continue;
                long s = m.PF.H.DataOffset + o.ByteOffset;
                var mb = MonoBehaviourBaseParser.Parse(m.B, s, s + o.ByteSize);
                if (mb.Error != null) continue;
                instances++;
                int cs = (int)mb.ParseEnd, len = (int)(s + o.ByteSize - mb.ParseEnd);
                string owner = m.OwnerGoOfComponent.TryGetValue(o.PathId, out var gp) && m.Go.TryGetValue(gp, out var g) ? g.Name : "<none>";
                var refs = new List<(int off, long pid, string name)>();
                var seen = new HashSet<long>();
                for (int off = 0; off + 12 <= len; off += 4)
                {
                    if (BitConverter.ToInt32(m.B, cs + off) != 0) continue;
                    long pid = BitConverter.ToInt64(m.B, cs + off + 4);
                    if (pid == 0 || !seen.Add(pid)) continue;
                    if (!m.ByPathId.TryGetValue(pid, out var ro) || ro.TypeId < 0 || ro.TypeId >= m.PF.Types.Count) continue;
                    if (m.PF.Types[ro.TypeId].ClassId != 1) continue;
                    if (!m.Go.TryGetValue(pid, out var rg)) continue;
                    refs.Add((off, pid, rg.Name));
                }
                Console.WriteLine($"{Path.GetFileName(f)} mb pathId={o.PathId} len={len} facility=\"{owner}\" -> {refs.Count} GameObject ref(s)");
                tierCounts[refs.Count] = tierCounts.TryGetValue(refs.Count, out var tc) ? tc + 1 : 1;
                foreach (var (off, pid, name) in refs.OrderBy(x => x.off))
                {
                    prefabRefs++;
                    int nodes = 0; string spawnInfo = "no spawn node";
                    if (m.TrOfGo.TryGetValue(pid, out var tp))
                    {
                        var found = new List<(string name, float[] pos)>();
                        // Full TRS composition (rotation and scale, not just translation) so a spawn marker
                        // under a rotated intermediate node is placed correctly. The prefab root's OWN
                        // transform is deliberately excluded: a scene-root prefab's m_LocalPosition is
                        // authoring residue, and the useful quantity is the marker's offset within the prefab.
                        void Walk(long trp, float[] acc, float[] rot, float[] scl, bool isRoot)
                        {
                            if (!m.Tr.TryGetValue(trp, out var t)) return;
                            if (t.GameObject.FileId != 0 || !m.Go.TryGetValue(t.GameObject.PathId, out var go)) return;
                            nodes++;
                            float[] here = acc;
                            if (!isRoot)
                            {
                                var scaled = new[] { t.Pos[0] * scl[0], t.Pos[1] * scl[1], t.Pos[2] * scl[2] };
                                var rotated = QRot(rot, scaled);
                                here = new[] { acc[0] + rotated[0], acc[1] + rotated[1], acc[2] + rotated[2] };
                            }
                            var nrot = QMul(rot, t.Rot);
                            var nscl = new[] { scl[0] * t.Scale[0], scl[1] * t.Scale[1], scl[2] * t.Scale[2] };
                            if (go.Name.EndsWith("_spawn", StringComparison.Ordinal) || go.Name == "SpawnPoint")
                                found.Add((go.Name, here));
                            foreach (var c in t.Children) if (c.FileId == 0) Walk(c.PathId, here, nrot, nscl, false);
                        }
                        Walk(tp, new[] { 0f, 0f, 0f }, new[] { 0f, 0f, 0f, 1f }, new[] { 1f, 1f, 1f }, true);
                        if (found.Count > 0)
                        {
                            withSpawn++;
                            spawnInfo = string.Join("; ", found.Select(x => $"\"{x.name}\" at ({x.pos[0]:G8},{x.pos[1]:G8},{x.pos[2]:G8}) rel. prefab root"));
                        }
                    }
                    Console.WriteLine($"    +{off,-5} pathId={pid,-7} \"{name,-26}\" nodes={nodes,-5} {spawnInfo}");
                }
            }
        }
        Console.WriteLine($"\ninstances={instances}; GameObject refs total={prefabRefs}; refs whose subtree has a spawn marker={withSpawn} of {prefabRefs}");
        Console.WriteLine("GameObject-ref count per instance:");
        foreach (var kv in tierCounts.OrderBy(x => x.Key)) Console.WriteLine($"  {kv.Key} refs x{kv.Value} instance(s)");
    }

    // ---------------------------------------------------------------- radialscan

    // Locates the stored surface *direction* of a static ground object. Candidate signature: three consecutive
    // float32 whose vector magnitude sits inside a plausible planetary-radius band, at least two components
    // large enough not to be padding. Per instance the owning GameObject and its ancestor chain (i.e. the body)
    // are printed alongside the implied latitude/longitude and the magnitude -- so the magnitude can be checked
    // against the body's independently-derived radius (15-celestial-body-data.md SS4), which is an oracle this
    // scan knows nothing about. Grouped by offset-from-end as well as offset-from-start because a leading
    // variable-length name shifts every absolute offset (doc 14 SS7.15's lesson).
    public static void RadialScan(string[] files, string scriptIdHex, double magLo, double magHi)
    {
        var target = Convert.FromHexString(scriptIdHex);
        int instances = 0, withCandidate = 0;
        var byOffFromEnd = new Dictionary<int, int>();
        foreach (var f in files)
        {
            var m = Load(f);
            if (m == null) continue;
            foreach (var o in m.PF.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= m.PF.Types.Count) continue;
                var te = m.PF.Types[o.TypeId];
                if (te.ClassId != 114 || te.ScriptId == null || !te.ScriptId.AsSpan().SequenceEqual(target)) continue;
                long s = m.PF.H.DataOffset + o.ByteOffset;
                var mb = MonoBehaviourBaseParser.Parse(m.B, s, s + o.ByteSize);
                if (mb.Error != null) continue;
                instances++;
                int cs = (int)mb.ParseEnd, len = (int)(s + o.ByteSize - mb.ParseEnd);
                string owner = m.OwnerGoOfComponent.TryGetValue(o.PathId, out var gp) && m.Go.TryGetValue(gp, out var g) ? g.Name : "<none>";
                string body = "?";
                if (m.OwnerGoOfComponent.TryGetValue(o.PathId, out var gp2))
                {
                    long cur = gp2;
                    for (int i = 0; i < 12; i++)
                    {
                        if (!m.TrOfGo.TryGetValue(cur, out var tp) || !m.Tr.TryGetValue(tp, out var t)) break;
                        if (t.Father.FileId != 0 || t.Father.PathId == 0) break;
                        if (!m.Tr.TryGetValue(t.Father.PathId, out var ft) || ft.GameObject.FileId != 0) break;
                        if (!m.Go.TryGetValue(ft.GameObject.PathId, out var fg)) break;
                        body = fg.Name;
                        cur = ft.GameObject.PathId;
                    }
                }
                bool any = false;
                for (int off = 0; off + 12 <= len; off += 4)
                {
                    double x = BitConverter.ToSingle(m.B, cs + off);
                    double y = BitConverter.ToSingle(m.B, cs + off + 4);
                    double z = BitConverter.ToSingle(m.B, cs + off + 8);
                    if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z)) continue;
                    double r = Math.Sqrt(x * x + y * y + z * z);
                    if (r < magLo || r > magHi) continue;
                    int big = (Math.Abs(x) >= 100 ? 1 : 0) + (Math.Abs(y) >= 100 ? 1 : 0) + (Math.Abs(z) >= 100 ? 1 : 0);
                    if (big < 2) continue;
                    double lat = Math.Asin(y / r) * 180 / Math.PI;
                    double lon = Math.Atan2(z, x) * 180 / Math.PI;
                    int fromEnd = len - off;
                    byOffFromEnd[fromEnd] = byOffFromEnd.TryGetValue(fromEnd, out var fc) ? fc + 1 : 1;
                    Console.WriteLine($"  {Path.GetFileName(f),-20} pathId={o.PathId,-7} len={len,-5} +{off,-5} (-{fromEnd,-4}) " +
                                      $"({x,11:G8},{y,11:G8},{z,11:G8}) |v|={r,11:F1} lat={lat,10:F5} lon={lon,11:F5}  owner=\"{owner}\" body=\"{body}\"");
                    any = true;
                }
                if (any) withCandidate++;
            }
        }
        Console.WriteLine($"\nscriptId={scriptIdHex}: instances={instances}, instances with >=1 candidate triple in [{magLo},{magHi}]: {withCandidate}");
        Console.WriteLine("candidate count by offset-from-end-of-object:");
        foreach (var kv in byOffFromEnd.OrderByDescending(x => x.Value)) Console.WriteLine($"  -{kv.Key,-6} x{kv.Value}");
    }

    // ---------------------------------------------------------------- facilitytally

    // One line per scene-root GameObject whose name matches the pattern, with the whole descendant subtree
    // characterised: node count, MeshFilter/Mesh accounting, collider counts, and whether the subtree contains
    // the two marker nodes ground facilities are expected to carry. Exists because the per-facility question
    // (04 SS3's acceptance bar) is "all of them, with the denominator", which a per-subtree `subtree` run
    // cannot state.
    public static void FacilityTally(string[] files, string which, string pattern, bool rootsOnly)
    {
        var m = LoadOne(files, which);
        if (m == null) return;
        var rx = new System.Text.RegularExpressions.Regex(pattern);
        int roots = 0, sumNodes = 0, sumFilters = 0, sumOk = 0, withSpawn = 0, withAnchor = 0, sumMeshBytes = 0;
        var meshStatusTotal = new Dictionary<MeshRef, int>();
        var colliderTotal = new Dictionary<int, int>();
        Console.WriteLine($"{"root",-42}{"nodes",7}{"filt",6}{"mesh",6}{"MC",5}{"BC",5}{"CC",5}{"SC",5}{"anim",6}{"meshKB",8}  spawn anchor  rootLocalPos");
        foreach (var (pid, g) in m.Go.OrderBy(x => x.Value.Name, StringComparer.Ordinal))
        {
            if (!rx.IsMatch(g.Name)) continue;
            if (!m.TrOfGo.TryGetValue(pid, out var tp) || !m.Tr.TryGetValue(tp, out var rt)) continue;
            bool isRoot = rt.Father.FileId == 0 && rt.Father.PathId == 0;
            if (rootsOnly && !isRoot) continue;
            roots++;
            int nodes = 0, filters = 0, ok = 0; long meshBytes = 0;
            var seen = new HashSet<long>();
            var cls = new Dictionary<int, int>();
            bool spawn = false, anchor = false;
            void Walk(long trPathId)
            {
                if (!m.Tr.TryGetValue(trPathId, out var t)) return;
                if (t.GameObject.FileId != 0 || !m.Go.TryGetValue(t.GameObject.PathId, out var go)) return;
                nodes++;
                if (go.Name.EndsWith("_spawn", StringComparison.Ordinal) || go.Name == "SpawnPoint") spawn = true;
                if (go.Name == "MarkerAnchor") anchor = true;
                foreach (var c in go.Components)
                {
                    if (c.FileId != 0 || !m.ByPathId.TryGetValue(c.PathId, out var co)) continue;
                    if (co.TypeId < 0 || co.TypeId >= m.PF.Types.Count) continue;
                    int cid = m.PF.Types[co.TypeId].ClassId;
                    cls[cid] = cls.TryGetValue(cid, out var cc) ? cc + 1 : 1;
                    colliderTotal[cid] = colliderTotal.TryGetValue(cid, out var ct) ? ct + 1 : 1;
                    if (cid != 33) continue;
                    filters++;
                    var mesh = MeshOfFilter(m, c.PathId);
                    meshStatusTotal[mesh.status] = meshStatusTotal.TryGetValue(mesh.status, out var mst) ? mst + 1 : 1;
                    if (mesh.status != MeshRef.Ok) continue;
                    ok++;
                    if (seen.Add(mesh.pathId) && m.ByPathId.TryGetValue(mesh.pathId, out var mo)) meshBytes += mo.ByteSize;
                }
                foreach (var c in t.Children) if (c.FileId == 0) Walk(c.PathId);
            }
            Walk(tp);
            sumNodes += nodes; sumFilters += filters; sumOk += ok; sumMeshBytes += (int)meshBytes;
            if (spawn) withSpawn++;
            if (anchor) withAnchor++;
            int C(int k) => cls.TryGetValue(k, out var v) ? v : 0;
            Console.WriteLine($"{g.Name,-42}{nodes,7}{filters,6}{ok,6}{C(64),5}{C(65),5}{C(136),5}{C(135),5}{C(95) + C(111),6}{meshBytes / 1024,8}  {(spawn ? "  Y  " : "  .  ")} {(anchor ? "  Y   " : "  .   ")} ({rt.Pos[0]:G8},{rt.Pos[1]:G8},{rt.Pos[2]:G8})");
        }
        Console.WriteLine($"\nroots matching /{pattern}/{(rootsOnly ? " that are scene roots" : "")}: {roots}");
        Console.WriteLine($"total descendant GameObjects: {sumNodes}");
        Console.WriteLine($"total MeshFilters: {sumFilters}; m_Mesh resolving to a classId==43 Mesh: {sumOk}");
        Console.WriteLine($"  m_Mesh disposition: {string.Join(", ", meshStatusTotal.OrderByDescending(x => x.Value).Select(kv => $"{kv.Key}={kv.Value}"))}");
        Console.WriteLine($"total distinct-per-root Mesh bytes: {sumMeshBytes}");
        Console.WriteLine($"roots whose subtree contains a spawn node: {withSpawn} of {roots}");
        Console.WriteLine($"roots whose subtree contains a MarkerAnchor: {withAnchor} of {roots}");
        Console.WriteLine("component classId totals across all matched subtrees:");
        foreach (var kv in colliderTotal.OrderByDescending(x => x.Value))
            Console.WriteLine($"  {kv.Key,-6} {(Types.Known.TryGetValue(kv.Key, out var n) ? n : "?"),-24} x{kv.Value}");
    }

    // ---------------------------------------------------------------- latlonscan

    // Oracle-driven search for a stored surface coordinate (05 SS1/SS3). A geographic coordinate pair has a
    // value signature almost nothing else has: two adjacent float64s where the first is confined to
    // [-90,90], the second to [-180,180], neither is zero, and at least one has a fractional part (an
    // authored site coordinate is not a round number). Scanned at every 4-byte-aligned offset of every
    // MonoBehaviour in one file, with the owning GameObject named, so the hits can be judged by *who owns
    // them* rather than by the numbers looking plausible.
    public static void LatLonScan(string[] files, string which, double latAbsMax, double lonAbsMax)
    {
        var m = LoadOne(files, which);
        if (m == null) return;
        int scannedObjects = 0, hits = 0;
        var perOwner = new Dictionary<string, int>();
        foreach (var o in m.PF.Objects)
        {
            if (o.TypeId < 0 || o.TypeId >= m.PF.Types.Count) continue;
            var te = m.PF.Types[o.TypeId];
            if (te.ClassId != 114) continue;
            long s = m.PF.H.DataOffset + o.ByteOffset;
            var mb = MonoBehaviourBaseParser.Parse(m.B, s, s + o.ByteSize);
            if (mb.Error != null) continue;
            int cs = (int)mb.ParseEnd, len = (int)(s + o.ByteSize - mb.ParseEnd);
            scannedObjects++;
            for (int off = 0; off + 16 <= len; off += 4)
            {
                double a = BitConverter.ToDouble(m.B, cs + off);
                double bb = BitConverter.ToDouble(m.B, cs + off + 8);
                if (!Plaus(a, latAbsMax) || !Plaus(bb, lonAbsMax)) continue;
                if (a == Math.Floor(a) && bb == Math.Floor(bb)) continue;   // authored coords have fractions
                string owner = m.OwnerGoOfComponent.TryGetValue(o.PathId, out var gp) && m.Go.TryGetValue(gp, out var g) ? g.Name : "<none>";
                string sid = te.ScriptId != null ? BitConverter.ToString(te.ScriptId).Replace("-", "") : "?";
                hits++;
                perOwner[owner] = perOwner.TryGetValue(owner, out var pc) ? pc + 1 : 1;
                double alt = off + 24 <= len ? BitConverter.ToDouble(m.B, cs + off + 16) : double.NaN;
                Console.WriteLine($"  pathId={o.PathId,-8} +{off,-5} lat={a,14:F7} lon={bb,14:F7} next={alt,16:G9}  scriptId={sid} owner=\"{owner}\"");
            }
        }
        Console.WriteLine($"\n{which}: MonoBehaviours scanned {scannedObjects}, adjacent-double pairs matching the coordinate signature: {hits}");
        Console.WriteLine("by owning GameObject:");
        foreach (var kv in perOwner.OrderByDescending(x => x.Value)) Console.WriteLine($"  {kv.Key,-32} x{kv.Value}");
    }

    // Corpus-wide search for a float64 (or float32) inside a narrow value window, reported with the owning
    // GameObject and scriptId. Used the way 05 SS1 prescribes: the *publicly known* longitude band of the home
    // body's space centre is an oracle independent of any parse, so a window around it either finds a field or
    // proves none exists to find. Narrow windows keep the false-positive rate measurable rather than assumed.
    public static void NumRange(string[] files, double lo, double hi, bool f32)
    {
        int hits = 0, scanned = 0;
        var perScript = new Dictionary<string, int>();
        foreach (var f in files)
        {
            var m = Load(f);
            if (m == null) continue;
            foreach (var o in m.PF.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= m.PF.Types.Count) continue;
                var te = m.PF.Types[o.TypeId];
                if (te.ClassId != 114) continue;
                long s = m.PF.H.DataOffset + o.ByteOffset;
                var mb = MonoBehaviourBaseParser.Parse(m.B, s, s + o.ByteSize);
                if (mb.Error != null) continue;
                int cs = (int)mb.ParseEnd, len = (int)(s + o.ByteSize - mb.ParseEnd);
                scanned++;
                int width = f32 ? 4 : 8;
                for (int off = 0; off + width <= len; off += 4)
                {
                    double v = f32 ? BitConverter.ToSingle(m.B, cs + off) : BitConverter.ToDouble(m.B, cs + off);
                    if (!double.IsFinite(v) || v < lo || v > hi) continue;
                    string owner = m.OwnerGoOfComponent.TryGetValue(o.PathId, out var gp) && m.Go.TryGetValue(gp, out var g) ? g.Name : "<none>";
                    string sid = te.ScriptId != null ? BitConverter.ToString(te.ScriptId).Replace("-", "") : "?";
                    perScript[sid] = perScript.TryGetValue(sid, out var pc) ? pc + 1 : 1;
                    hits++;
                    Console.WriteLine($"  {Path.GetFileName(f),-22} pathId={o.PathId,-8} +{off,-5} v={v,20:G12}  scriptId={sid} owner=\"{owner}\"");
                }
            }
        }
        Console.WriteLine($"\nMonoBehaviours scanned {scanned}; {(f32 ? "float32" : "float64")} values in [{lo},{hi}]: {hits}");
        foreach (var kv in perScript.OrderByDescending(x => x.Value)) Console.WriteLine($"  {kv.Key} x{kv.Value}");
    }

    // Corpus validation for the (latitude, longitude, altitude) float64 triple: every instance of one
    // scriptId, the offsets at which a triple satisfying the joint constraint occurs, and the owning
    // GameObject plus its topmost ancestor (the body). The joint constraint -- lat in [-90,90], lon in
    // [-180,180], altitude in [-1e4,1e5], and not all three integral -- is what makes this an oracle rather
    // than a guess: reporting the offset *recurrence* across independent instances is the evidence (05 SS1).
    public static void SiteCoords(string[] files, string scriptIdHex)
    {
        var target = Convert.FromHexString(scriptIdHex);
        int instances = 0, withTriple = 0;
        var byOffFromEnd = new Dictionary<int, int>();
        foreach (var f in files)
        {
            var m = Load(f);
            if (m == null) continue;
            foreach (var o in m.PF.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= m.PF.Types.Count) continue;
                var te = m.PF.Types[o.TypeId];
                if (te.ClassId != 114 || te.ScriptId == null || !te.ScriptId.AsSpan().SequenceEqual(target)) continue;
                long s = m.PF.H.DataOffset + o.ByteOffset;
                var mb = MonoBehaviourBaseParser.Parse(m.B, s, s + o.ByteSize);
                if (mb.Error != null) continue;
                instances++;
                int cs = (int)mb.ParseEnd, len = (int)(s + o.ByteSize - mb.ParseEnd);
                string owner = m.OwnerGoOfComponent.TryGetValue(o.PathId, out var gp) && m.Go.TryGetValue(gp, out var g) ? g.Name : "<none>";
                string body = "<root>";
                if (m.OwnerGoOfComponent.TryGetValue(o.PathId, out var gp2))
                {
                    long cur = gp2;
                    for (int i = 0; i < 12; i++)
                    {
                        if (!m.TrOfGo.TryGetValue(cur, out var tp) || !m.Tr.TryGetValue(tp, out var t)) break;
                        if (t.Father.FileId != 0 || t.Father.PathId == 0) break;
                        if (!m.Tr.TryGetValue(t.Father.PathId, out var ft) || ft.GameObject.FileId != 0) break;
                        if (!m.Go.TryGetValue(ft.GameObject.PathId, out var fg)) break;
                        body = fg.Name; cur = ft.GameObject.PathId;
                    }
                }
                bool any = false;
                for (int off = 0; off + 24 <= len; off += 4)
                {
                    double la = BitConverter.ToDouble(m.B, cs + off);
                    double lo = BitConverter.ToDouble(m.B, cs + off + 8);
                    double al = BitConverter.ToDouble(m.B, cs + off + 16);
                    if (!double.IsFinite(la) || !double.IsFinite(lo) || !double.IsFinite(al)) continue;
                    if (la == 0 || lo == 0) continue;
                    if (Math.Abs(la) > 90 || Math.Abs(lo) > 180 || al < -1e4 || al > 1e5) continue;
                    if (Math.Abs(la) < 1e-4 || Math.Abs(lo) < 1e-4) continue;
                    if (la == Math.Floor(la) && lo == Math.Floor(lo) && al == Math.Floor(al)) continue;
                    int fromEnd = len - off;
                    byOffFromEnd[fromEnd] = byOffFromEnd.TryGetValue(fromEnd, out var c) ? c + 1 : 1;
                    Console.WriteLine($"  {Path.GetFileName(f),-22} pathId={o.PathId,-7} len={len,-5} +{off,-5} (-{fromEnd,-4}) " +
                                      $"lat={la,13:F7} lon={lo,14:F7} alt={al,12:F4}  owner=\"{owner}\" body=\"{body}\"");
                    any = true;
                }
                if (!any) Console.WriteLine($"  {Path.GetFileName(f),-22} pathId={o.PathId,-7} len={len,-5} -- no triple -- owner=\"{owner}\" body=\"{body}\"");
                else withTriple++;
            }
        }
        Console.WriteLine($"\nscriptId={scriptIdHex}: instances={instances}, with >=1 (lat,lon,alt) triple: {withTriple}");
        Console.WriteLine("triple count by offset-from-end:");
        foreach (var kv in byOffFromEnd.OrderByDescending(x => x.Value)) Console.WriteLine($"  -{kv.Key,-6} x{kv.Value}");
    }

    static bool Plaus(double v, double absMax)
    {
        if (!double.IsFinite(v) || v == 0) return false;
        double a = Math.Abs(v);
        return a > 1e-6 && a <= absMax;
    }

    // ---------------------------------------------------------------- subtreembs

    public static void SubtreeMbs(string[] files, string which, long goPathId)
    {
        var m = LoadOne(files, which);
        if (m == null) return;
        if (!m.TrOfGo.TryGetValue(goPathId, out var rootTr)) { Console.Error.WriteLine("no Transform"); return; }
        var byScript = new Dictionary<string, List<string>>();
        int total = 0;

        void Walk(long trPathId, string path)
        {
            if (!m.Tr.TryGetValue(trPathId, out var t)) return;
            if (t.GameObject.FileId != 0 || !m.Go.TryGetValue(t.GameObject.PathId, out var g)) return;
            string here = path.Length == 0 ? g.Name : path + "/" + g.Name;
            foreach (var c in g.Components)
            {
                if (c.FileId != 0 || !m.ByPathId.TryGetValue(c.PathId, out var co)) continue;
                if (co.TypeId < 0 || co.TypeId >= m.PF.Types.Count) continue;
                var te = m.PF.Types[co.TypeId];
                if (te.ClassId != 114 || te.ScriptId == null) continue;
                total++;
                string sid = BitConverter.ToString(te.ScriptId).Replace("-", "");
                if (!byScript.TryGetValue(sid, out var l)) byScript[sid] = l = new();
                l.Add($"pathId={co.PathId,-8} size={co.ByteSize,-6} {here}");
            }
            foreach (var c in t.Children) if (c.FileId == 0) Walk(c.PathId, here);
        }

        Walk(rootTr, "");
        Console.WriteLine($"MonoBehaviours in subtree: {total}, distinct scriptIds: {byScript.Count}\n");
        foreach (var kv in byScript.OrderByDescending(x => x.Value.Count))
        {
            var sizes = kv.Value.Select(v => v).ToList();
            Console.WriteLine($"scriptId={kv.Key}  x{kv.Value.Count}");
            foreach (var e in kv.Value) Console.WriteLine($"    {e}");
        }
    }
}
