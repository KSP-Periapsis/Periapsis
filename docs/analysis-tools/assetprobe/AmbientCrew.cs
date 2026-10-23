// Instrument for OBS-2026-10-23 (ambient crew figures in the two vessel-editor interiors).
//
//   ambientcrew <file> <rootName>
//       Walks the whole subtree of the GameObject named <rootName> in <file> (e.g. "VABCrew" in level17) and,
//       for every node, prints its local TRS and its position composed into the crew root's frame, plus:
//         Animation           -> each clip's m_Name, resolved through the externals table (doc 30's animcomp
//                                layout, 44 + 12n bytes);
//         MonoBehaviour       -> scriptId, own-data length, and the custom region after the base fields
//                                (doc 14 SS7.8) as aligned 4-byte words, each shown as float32/int32, with any
//                                12-byte (int32 fileId, int64 pathId) window that names an in-file GameObject
//                                or Transform labelled with that node's name;
//         SkinnedMeshRenderer -> m_Mesh's name (Renderer.cs prefix + SkinnedMeshRenderer.cs tail);
//         MeshFilter          -> m_Mesh's name;
//         AudioSource         -> flagged (presence only).
//       Ends with a per-actor-group tally (direct children of the root's direct children).
//
//   clipkeys <file> <clipPathId>
//       One AnimationClip (AnimClip.cs layout): every dense curve's path, kind, key count, and every key's
//       (time, value). For the baked prop paths in the editor interiors.
//
// Public Unity engine layouts only, same provenance category as the parsers it reuses. No game code consulted.
using System.Text;

static class AmbientCrew
{
    public static void Run(string[] files, string which, string rootName)
    {
        var m = KscProbe.Load(files.First(f => Path.GetFileName(f).Equals(which, StringComparison.OrdinalIgnoreCase)));
        if (m == null) { Console.Error.WriteLine("load failed"); return; }
        string dataDir = Path.GetDirectoryName(Path.GetFullPath(files[0]))!;
        var self = ExternalsMode.IndexFile(files.First(f => Path.GetFileName(f).Equals(which, StringComparison.OrdinalIgnoreCase)))!;
        var extIdx = new Dictionary<int, (string path, FileIndex? fi)>();

        string ExtName(int fileId, long pathId)
        {
            if (fileId == 0)
                return m.ByPathId.TryGetValue(pathId, out var o) ? CrewFigure.NameAt(m.B, m.PF.H.DataOffset + o.ByteOffset, m.PF.H.DataOffset + o.ByteOffset + o.ByteSize) : "<dangling>";
            if (!extIdx.TryGetValue(fileId, out var e))
            {
                var p = fileId - 1 < self.Externals.Count ? ExternalsMode.ResolveExternalPath(dataDir, self.Externals[fileId - 1].PathName) : null;
                extIdx[fileId] = e = (p ?? "?", p == null ? null : ExternalsMode.IndexFile(p));
            }
            if (e.fi == null || !e.fi.ByPathId.TryGetValue(pathId, out var to)) return $"<ext{fileId}:{pathId} unresolved>";
            return (ExternalsMode.ReadLeadingName(e.path, e.fi.DataOffset, to) ?? "<noname>") + $" [{Path.GetFileName(e.path)}:{pathId}]";
        }

        string NodeName(long pathId)
        {
            if (m.Go.TryGetValue(pathId, out var g)) return "GO:" + g.Name;
            if (m.Tr.TryGetValue(pathId, out var t) && t.GameObject.FileId == 0 && m.Go.TryGetValue(t.GameObject.PathId, out var g2)) return "TR:" + g2.Name;
            return "";
        }

        var root = m.Go.FirstOrDefault(kv => kv.Value.Name == rootName);
        if (root.Value == null || !m.TrOfGo.TryGetValue(root.Key, out var rootTr)) { Console.Error.WriteLine($"no \"{rootName}\""); return; }

        var groupTally = new SortedDictionary<string, SortedDictionary<string, int>>();
        var clipSets = new Dictionary<string, string>();
        var audio = new List<string>();

        void Walk(long trPid, int depth, float[] pq, float[] pp, float[] ps, string group)
        {
            var t = m.Tr[trPid];
            var g = m.Go[t.GameObject.PathId];
            // compose child into the crew-root frame: p' = pp + pq*(ps*p), q' = pq*q, s' = ps*s
            var sp = new[] { ps[0] * t.Pos[0], ps[1] * t.Pos[1], ps[2] * t.Pos[2] };
            var rp = QRot(pq, sp);
            var wp = depth == 0 ? new float[3] : new[] { pp[0] + rp[0], pp[1] + rp[1], pp[2] + rp[2] };
            var wq = depth == 0 ? new float[] { 0, 0, 0, 1 } : QMul(pq, t.Rot);
            var ws = depth == 0 ? new float[] { 1, 1, 1 } : new[] { ps[0] * t.Scale[0], ps[1] * t.Scale[1], ps[2] * t.Scale[2] };
            if (depth == 2) { if (!groupTally.TryGetValue(group, out var d)) groupTally[group] = d = new(); d[g.Name] = d.TryGetValue(g.Name, out var c) ? c + 1 : 1; }

            var sb = new StringBuilder();
            sb.Append($"{new string(' ', depth * 2)}\"{g.Name}\"{(g.IsActive ? "" : " INACTIVE")} lp=({t.Pos[0]:G7},{t.Pos[1]:G7},{t.Pos[2]:G7}) lq=({t.Rot[0]:G4},{t.Rot[1]:G4},{t.Rot[2]:G4},{t.Rot[3]:G4}) ls=({t.Scale[0]:G5},{t.Scale[1]:G5},{t.Scale[2]:G5})");
            if (depth >= 1) sb.Append($" rootframe p=({wp[0]:F3},{wp[1]:F3},{wp[2]:F3}) yaw={Yaw(wq):F1} s={ws[0]:G5}");
            Console.WriteLine(sb.ToString());
            foreach (var c in g.Components)
            {
                if (c.FileId != 0 || !m.ByPathId.TryGetValue(c.PathId, out var co) || co.TypeId < 0) continue;
                var te = m.PF.Types[co.TypeId];
                long s = m.PF.H.DataOffset + co.ByteOffset, e = s + co.ByteSize;
                string ind = new string(' ', depth * 2 + 4);
                switch (te.ClassId)
                {
                    case 111:
                    {
                        var a = CrewFigure.ParseAnim(m.B, s, e);
                        var names = a.Clips.Select(x => ExtName(x.FileId, x.PathId).Split(" [")[0]).ToList();
                        string def = a.Default.PathId == 0 ? "<none>" : ExtName(a.Default.FileId, a.Default.PathId);
                        Console.WriteLine($"{ind}Animation exact={a.Exact} wrap={a.WrapMode} playAuto={a.PlayAuto} cull={a.Culling} default={def}");
                        Console.WriteLine($"{ind}  clips({names.Count}): {string.Join(", ", names)}");
                        clipSets[g.Name.TrimEnd('0','1','2','3','4','5','6','7','8','9')] = string.Join(", ", names);
                        break;
                    }
                    case 114:
                    {
                        var mb = MonoBehaviourBaseParser.Parse(m.B, s, e);
                        string sid = te.ScriptId != null ? BitConverter.ToString(te.ScriptId).Replace("-", "") : "?";
                        Console.WriteLine($"{ind}MonoBehaviour {sid} size={co.ByteSize} custom={(mb.Error == null ? e - mb.ParseEnd : -1)}B{(mb.Error != null ? " ERR " + mb.Error : "")}");
                        if (mb.Error != null) break;
                        long q = mb.ParseEnd;
                        var words = new List<string>();
                        while (q + 4 <= e)
                        {
                            if (q + 12 <= e && BitConverter.ToInt32(m.B, (int)q) == 0)
                            {
                                long pid = BitConverter.ToInt64(m.B, (int)q + 4);
                                string nn = pid != 0 ? NodeName(pid) : "";
                                if (nn.Length > 0) { words.Add($"+{q - mb.ParseEnd}:PPtr({nn})"); q += 12; continue; }
                            }
                            int iv = BitConverter.ToInt32(m.B, (int)q); float fv = BitConverter.ToSingle(m.B, (int)q);
                            words.Add($"+{q - mb.ParseEnd}:{(Math.Abs(fv) > 1e-6 && Math.Abs(fv) < 1e7 ? fv.ToString("G6") + "f" : iv.ToString())}");
                            q += 4;
                        }
                        Console.WriteLine($"{ind}  {string.Join(" ", words)}");
                        break;
                    }
                    case 137:
                    {
                        var ri = RendererParser.Parse(m.B, s, e, 137);
                        if (ri.Error != null) { Console.WriteLine($"{ind}SkinnedMeshRenderer prefix ERR {ri.Error}"); break; }
                        var ti = SkinnedTailParser.Parse(m.B, ri.ParseEnd, e);
                        Console.WriteLine($"{ind}SkinnedMeshRenderer mesh={ExtName(ti.Mesh.FileId, ti.Mesh.PathId)} bones={ti.Bones.Count} mats={ri.Materials.Count}");
                        break;
                    }
                    case 33:
                    {
                        var r = new LE(m.B, (int)s); r.P += 12; int fid = r.I32(); long pid = r.I64();
                        Console.WriteLine($"{ind}MeshFilter mesh={ExtName(fid, pid)}");
                        break;
                    }
                    case 82: audio.Add($"{g.Name} (pathId {t.GameObject.PathId})"); Console.WriteLine($"{ind}AudioSource"); break;
                }
            }
            foreach (var ch in t.Children)
                if (ch.FileId == 0 && m.Tr.ContainsKey(ch.PathId))
                    Walk(ch.PathId, depth + 1, wq, wp, ws, depth == 1 ? g.Name : group);
        }

        var rt = m.Tr[rootTr];
        Console.WriteLine($"== {which} \"{rootName}\": root lp=({rt.Pos[0]:G7},{rt.Pos[1]:G7},{rt.Pos[2]:G7}) ls=({rt.Scale[0]:G5},{rt.Scale[1]:G5},{rt.Scale[2]:G5}); rootframe = after root's own TRS ==");
        Walk(rootTr, 0, new float[] { 0, 0, 0, 1 }, new float[3], new float[] { 1, 1, 1 }, "");

        Console.WriteLine("\n-- actors per group (depth-2 nodes) --");
        foreach (var (grp, d) in groupTally)
            Console.WriteLine($"  {grp,-12} total={d.Values.Sum(),-3} {string.Join(", ", d.Select(kv => $"{kv.Key} x{kv.Value}"))}");
        Console.WriteLine("\n-- clip set per actor kind --");
        foreach (var (k, v) in clipSets.OrderBy(x => x.Key)) Console.WriteLine($"  {k}: {v}");
        Console.WriteLine($"\nAudioSource components in subtree: {audio.Count}{(audio.Count > 0 ? " -> " + string.Join("; ", audio) : "")}");
    }

    public static void ClipKeys(string[] files, string which, long pathId)
    {
        var f = files.First(x => Path.GetFileName(x).Equals(which, StringComparison.OrdinalIgnoreCase));
        var b = File.ReadAllBytes(f);
        var pf = SerializedFileParser.Parse(b);
        var o = pf.Objects.First(x => x.PathId == pathId);
        long s = pf.H.DataOffset + o.ByteOffset;
        var c = ClipParser.Parse(b, s, s + o.ByteSize);
        Console.WriteLine($"clip \"{c.Name}\" exact={(c.Error == null)} rate={c.SampleRate} wrap={c.WrapMode} len={c.Length:0.####} curves={c.Curves.Count}");
        foreach (var cv in c.Curves)
        {
            Console.WriteLine($"  {cv.Kind,-5} \"{cv.Path}\"{(cv.Attr.Length > 0 ? " ." + cv.Attr : "")} keys={cv.Keys} t=[{cv.T0:0.###},{cv.T1:0.###}]");
            foreach (var (t, v) in cv.KeyVals) Console.WriteLine($"      t={t,8:0.###}  ({string.Join(", ", v.Select(x => x.ToString("G6")))})");
        }
    }

    static float[] QRot(float[] q, float[] v)
    {
        float x = q[0], y = q[1], z = q[2], w = q[3];
        float tx = 2 * (y * v[2] - z * v[1]), ty = 2 * (z * v[0] - x * v[2]), tz = 2 * (x * v[1] - y * v[0]);
        return new[] { v[0] + w * tx + (y * tz - z * ty), v[1] + w * ty + (z * tx - x * tz), v[2] + w * tz + (x * ty - y * tx) };
    }

    static float[] QMul(float[] a, float[] b) => new[]
    {
        a[3] * b[0] + a[0] * b[3] + a[1] * b[2] - a[2] * b[1],
        a[3] * b[1] - a[0] * b[2] + a[1] * b[3] + a[2] * b[0],
        a[3] * b[2] + a[0] * b[1] - a[1] * b[0] + a[2] * b[3],
        a[3] * b[3] - a[0] * b[0] - a[1] * b[1] - a[2] * b[2],
    };

    // heading of the node's local +z about +y, degrees
    static double Yaw(float[] q) { var f = QRot(q, new float[] { 0, 0, 1 }); return Math.Atan2(f[0], f[2]) * 180 / Math.PI; }
}
