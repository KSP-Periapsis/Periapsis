// Instruments for doc 14 SS7.13-SS7.17: decoding the small game-authored MonoBehaviours attached under a
// body's PQS GameObject (_TextureAtlas, _PQSROCControl, _CoastlineLOD, _LandClassOcean, _Height,
// _HeightNoise). These have no public schema at all (doc 14 SS7.6), so the only legitimate technique is the
// one 05 prescribes: enumerate every instance corpus-wide, label each by the body it actually hangs under
// (which requires walking Transform.m_Father, SS7.9), and read the same relative offset across every instance
// so a per-body pattern can be seen statistically rather than guessed from one file.
//
// Three modes:
//   ancestry    -- instance -> owning GameObject -> full m_Father name chain. Answers "which body is this?"
//   customtable -- per-offset int32/float32 table across every instance, columns labelled by body.
//   refnames    -- blind PPtr scan (same shape as GameObjectMode.ScanPPtr) but with the referenced object's
//                  own m_Name resolved and the source instance labelled by body.
using System.Text;

static class PqsProbe
{
    class FileMaps
    {
        public byte[] B = Array.Empty<byte>();
        public ParsedFile PF = null!;
        public Dictionary<long, ObjEntry> ByPathId = new();
        public Dictionary<long, GameObjectInfo> GoByPathId = new();
        public Dictionary<long, TransformInfo> TransformByPathId = new();
        // component pathId -> owning GameObject pathId
        public Dictionary<long, long> OwnerGoOfComponent = new();
        // GameObject pathId -> its own Transform pathId
        public Dictionary<long, long> TransformOfGo = new();
    }

    static FileMaps? Load(string f)
    {
        var b = File.ReadAllBytes(f);
        var pf = SerializedFileParser.Parse(b);
        if (pf.Error != null) return null;
        var m = new FileMaps { B = b, PF = pf };
        foreach (var o in pf.Objects) m.ByPathId[o.PathId] = o;
        foreach (var o in pf.Objects)
        {
            if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
            int cid = pf.Types[o.TypeId].ClassId;
            long start = pf.H.DataOffset + o.ByteOffset;
            if (cid == 1)
            {
                var g = GameObjectParser.Parse(b, start, start + o.ByteSize);
                if (g.Error != null) continue;
                m.GoByPathId[o.PathId] = g;
                foreach (var c in g.Components) if (c.FileId == 0) m.OwnerGoOfComponent[c.PathId] = o.PathId;
            }
            else if (cid == 4 || cid == 224)
            {
                var t = TransformParser.Parse(b, start, start + o.ByteSize);
                if (t.Error != null) continue;
                m.TransformByPathId[o.PathId] = t;
            }
        }
        foreach (var (tPathId, t) in m.TransformByPathId)
            if (t.GameObject.FileId == 0) m.TransformOfGo[t.GameObject.PathId] = tPathId;
        return m;
    }

    // Walk m_Father upward from a GameObject, returning ancestor names nearest-first.
    static List<string> Chain(FileMaps m, long goPathId, int maxUp = 12)
    {
        var names = new List<string>();
        long cur = goPathId;
        for (int i = 0; i < maxUp; i++)
        {
            if (!m.TransformOfGo.TryGetValue(cur, out var tp)) break;
            if (!m.TransformByPathId.TryGetValue(tp, out var t)) break;
            if (t.Father.FileId != 0 || t.Father.PathId == 0) break;
            if (!m.TransformByPathId.TryGetValue(t.Father.PathId, out var ft)) break;
            if (ft.GameObject.FileId != 0 || !m.GoByPathId.TryGetValue(ft.GameObject.PathId, out var fg)) break;
            names.Add(fg.Name);
            cur = ft.GameObject.PathId;
        }
        return names;
    }

    class Inst
    {
        public string File = "";
        public long PathId;
        public string Owner = "";
        public List<string> Ancestors = new();
        public long CustomStart;
        public int CustomLen;
        public long ObjStart;
        public byte[] B = Array.Empty<byte>();
        public FileMaps Maps = null!;
        public string Label(int depth) =>
            depth == 0 ? Owner : (Ancestors.Count >= depth ? Ancestors[depth - 1] : $"?{PathId}");
    }

    static List<Inst> Instances(string[] files, string scriptIdHex)
    {
        var target = Convert.FromHexString(scriptIdHex);
        var result = new List<Inst>();
        foreach (var f in files)
        {
            var m = Load(f);
            if (m == null) continue;
            bool any = false;
            foreach (var o in m.PF.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= m.PF.Types.Count) continue;
                var te = m.PF.Types[o.TypeId];
                if (te.ClassId != 114 || te.ScriptId == null || !te.ScriptId.AsSpan().SequenceEqual(target)) continue;
                long objStart = m.PF.H.DataOffset + o.ByteOffset;
                long objEnd = objStart + o.ByteSize;
                var mb = MonoBehaviourBaseParser.Parse(m.B, objStart, objEnd);
                if (mb.Error != null) continue;
                var inst = new Inst
                {
                    File = Path.GetFileName(f), PathId = o.PathId,
                    CustomStart = mb.ParseEnd, CustomLen = (int)(objEnd - mb.ParseEnd),
                    ObjStart = objStart, B = m.B, Maps = m,
                };
                if (m.OwnerGoOfComponent.TryGetValue(o.PathId, out var goPid) &&
                    m.GoByPathId.TryGetValue(goPid, out var go))
                {
                    inst.Owner = go.Name;
                    inst.Ancestors = Chain(m, goPid);
                }
                else inst.Owner = $"<no owner GO>";
                result.Add(inst);
                any = true;
            }
            if (!any) continue;
        }
        return result;
    }

    public static void Ancestry(string[] files, string scriptIdHex)
    {
        var insts = Instances(files, scriptIdHex);
        Console.WriteLine($"scriptId={scriptIdHex}: {insts.Count} instance(s) corpus-wide");
        foreach (var i in insts)
            Console.WriteLine($"  {i.File} pathId={i.PathId,-7} customLen={i.CustomLen,-6} owner=\"{i.Owner}\"  chain: {string.Join(" < ", i.Ancestors)}");
        var byLabel = insts.GroupBy(i => i.Label(1)).OrderBy(g => g.Key);
        Console.WriteLine("\nby parent GameObject name:");
        foreach (var g in byLabel) Console.WriteLine($"  {g.Key,-24} x{g.Count()}  customLens={string.Join(",", g.Select(x => x.CustomLen).Distinct().OrderBy(x => x))}");
    }

    // Per-offset value table across every instance. labelDepth 0 = owner GO name, 1 = its parent, 2 = grandparent.
    public static void CustomTable(string[] files, string scriptIdHex, int labelDepth, int maxOffset)
    {
        var insts = Instances(files, scriptIdHex);
        if (insts.Count == 0) { Console.WriteLine("no instances"); return; }
        insts = insts.OrderBy(i => i.Label(labelDepth)).ToList();
        int maxLen = insts.Max(i => i.CustomLen);
        if (maxOffset > 0) maxLen = Math.Min(maxLen, maxOffset);
        Console.WriteLine($"scriptId={scriptIdHex}  instances={insts.Count}  customLen(s)={string.Join(",", insts.Select(i => i.CustomLen).Distinct().OrderBy(x => x))}");
        Console.WriteLine("labels: " + string.Join(", ", insts.Select(i => $"{i.Label(labelDepth)}(len={i.CustomLen})")));
        Console.WriteLine();
        var hdr = new StringBuilder($"{"off",-6}{"type",-6}");
        foreach (var i in insts) hdr.Append(Trunc(i.Label(labelDepth), 13).PadLeft(14));
        Console.WriteLine(hdr.ToString());
        for (int off = 0; off + 4 <= maxLen; off += 4)
        {
            var hex = new StringBuilder($"{"+" + off,-6}{"hex",-6}");
            var i32 = new StringBuilder($"{"",-6}{"i32",-6}");
            var f32 = new StringBuilder($"{"",-6}{"f32",-6}");
            var f64 = new StringBuilder($"{"",-6}{"f64",-6}");
            bool anyF64 = false;
            foreach (var inst in insts)
            {
                if (off + 4 > inst.CustomLen) { hex.Append("".PadLeft(14)); i32.Append("".PadLeft(14)); f32.Append("".PadLeft(14)); f64.Append("".PadLeft(14)); continue; }
                int abs = (int)inst.CustomStart + off;
                hex.Append(BitConverter.ToString(inst.B, abs, 4).Replace("-", "").PadLeft(14));
                i32.Append(BitConverter.ToInt32(inst.B, abs).ToString().PadLeft(14));
                float fv = BitConverter.ToSingle(inst.B, abs);
                f32.Append(Fmt(fv).PadLeft(14));
                if (off + 8 <= inst.CustomLen)
                {
                    double dv = BitConverter.ToDouble(inst.B, abs);
                    string s = Fmt(dv);
                    f64.Append(s.PadLeft(14));
                    if (double.IsFinite(dv) && Math.Abs(dv) is > 1e-8 and < 1e12) anyF64 = true;
                }
                else f64.Append("".PadLeft(14));
            }
            Console.WriteLine(hex.ToString());
            Console.WriteLine(i32.ToString());
            Console.WriteLine(f32.ToString());
            if (anyF64) Console.WriteLine(f64.ToString());
            Console.WriteLine();
        }
    }

    static string Trunc(string s, int n) => s.Length <= n ? s : s.Substring(0, n);

    static string Fmt(double v)
    {
        if (double.IsNaN(v)) return "NaN";
        if (double.IsInfinity(v)) return "Inf";
        if (v == 0) return "0";
        double a = Math.Abs(v);
        if (a < 1e-8 || a > 1e12) return v.ToString("G3");
        return v.ToString("G7");
    }

    // Blind PPtr scan with the referenced object's own name resolved, and each source instance labelled by body.
    public static void RefNames(string[] files, string scriptIdHex, int labelDepth)
    {
        var insts = Instances(files, scriptIdHex);
        Console.WriteLine($"scriptId={scriptIdHex}  instances={insts.Count}");
        var byOffset = new SortedDictionary<int, List<string>>();
        foreach (var inst in insts.OrderBy(i => i.Label(labelDepth)))
        {
            for (int off = 0; off + 12 <= inst.CustomLen; off += 4)
            {
                int abs = (int)inst.CustomStart + off;
                int fileId = BitConverter.ToInt32(inst.B, abs);
                if (fileId != 0) continue;
                long pathId = BitConverter.ToInt64(inst.B, abs + 4);
                if (pathId == 0) continue;
                if (!inst.Maps.ByPathId.TryGetValue(pathId, out var refObj)) continue;
                if (refObj.TypeId < 0 || refObj.TypeId >= inst.Maps.PF.Types.Count) continue;
                string desc = Describe(inst.Maps, refObj);
                if (!byOffset.TryGetValue(off, out var l)) byOffset[off] = l = new();
                l.Add($"{inst.Label(labelDepth),-16} pathId={inst.PathId,-7} -> {desc}");
            }
        }
        Console.WriteLine("\noffsets with >=1 resolving PPtr, by offset:");
        foreach (var kv in byOffset)
        {
            Console.WriteLine($"  offset=+{kv.Key} hits={kv.Value.Count}");
            foreach (var e in kv.Value) Console.WriteLine($"      {e}");
        }
    }

    static string Describe(FileMaps m, ObjEntry o)
    {
        var te = m.PF.Types[o.TypeId];
        int cid = te.ClassId;
        string cls = Types.Known.TryGetValue(cid, out var n) ? $"{n}({cid})" : $"class{cid}";
        long start = m.PF.H.DataOffset + o.ByteOffset;
        string name = "";
        if (cid == 1)
        {
            if (m.GoByPathId.TryGetValue(o.PathId, out var g)) name = g.Name;
        }
        else if (cid == 114)
        {
            var mb = MonoBehaviourBaseParser.Parse(m.B, start, start + o.ByteSize);
            string sid = te.ScriptId != null ? BitConverter.ToString(te.ScriptId).Replace("-", "") : "?";
            string owner = m.OwnerGoOfComponent.TryGetValue(o.PathId, out var gp) && m.GoByPathId.TryGetValue(gp, out var g2) ? g2.Name : "?";
            return $"{cls} pathId={o.PathId} size={o.ByteSize} scriptId={sid} onGO=\"{owner}\"" + (mb.Error == null && mb.Name.Length > 0 ? $" mbName=\"{mb.Name}\"" : "");
        }
        else if (cid == 4 || cid == 224)
        {
            if (m.TransformByPathId.TryGetValue(o.PathId, out var t) && t.GameObject.FileId == 0 &&
                m.GoByPathId.TryGetValue(t.GameObject.PathId, out var g3)) name = $"(on GO \"{g3.Name}\")";
        }
        else
        {
            // NamedObject-derived (Material 21, Texture2D 28, Mesh 43, Shader 48, ...): m_Name is first.
            name = ReadName(m.B, start, start + o.ByteSize);
        }
        return $"{cls} pathId={o.PathId} size={o.ByteSize} \"{name}\"";
    }

    static string ReadName(byte[] b, long start, long end)
    {
        if (start + 4 > end) return "";
        int len = BitConverter.ToInt32(b, (int)start);
        if (len < 0 || len > 256 || start + 4 + len > end) return "";
        return Encoding.ASCII.GetString(b, (int)start + 4, len);
    }
}
