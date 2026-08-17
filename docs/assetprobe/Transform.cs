// Transform field layout for Unity 2019.4.18f1, SerializedFile version 21 (this corpus, doc 14 SS3).
// Layout sourced from AssetRipper/TypeTreeDumps (github.com/AssetRipper/TypeTreeDumps), exact version match,
// same provenance category as GameObject (doc14 SS7.5) -- public Unity engine layout, not the game's own code.
class TransformInfo
{
    public ComponentRef GameObject = new();
    public List<ComponentRef> Children = new();
    public ComponentRef Father = new();
    // m_LocalRotation (x,y,z,w) / m_LocalPosition (x,y,z) / m_LocalScale (x,y,z). Skipped by the hierarchy
    // walkers that only need parent/child links, but required by doc 17's launch-site placement work, which
    // has to compose a full TRS chain rather than just traverse it.
    public float[] Rot = new float[4];
    public float[] Pos = new float[3];
    public float[] Scale = new float[3];
    public long ParseEnd = -1;
    public string? Error;
}

static class TransformParser
{
    public static TransformInfo Parse(byte[] b, long objStart, long objEnd)
    {
        var t = new TransformInfo();
        try
        {
            var r = new LE(b, (int)objStart);
            if (!r.Can(12)) { t.Error = "gameObject"; return t; }
            t.GameObject = new ComponentRef { FileId = r.I32(), PathId = r.I64() };
            if (!r.Can(16 + 12 + 12)) { t.Error = "rotation/position/scale"; return t; }
            for (int i = 0; i < 4; i++) { t.Rot[i] = BitConverter.ToSingle(b, r.P); r.P += 4; }
            for (int i = 0; i < 3; i++) { t.Pos[i] = BitConverter.ToSingle(b, r.P); r.P += 4; }
            for (int i = 0; i < 3; i++) { t.Scale[i] = BitConverter.ToSingle(b, r.P); r.P += 4; }
            if (!r.Can(4)) { t.Error = "childrenCount"; return t; }
            int count = r.I32();
            if (count < 0 || count > 4096) { t.Error = "childrenCount-implausible"; return t; }
            for (int i = 0; i < count; i++)
            {
                if (!r.Can(12)) { t.Error = "childPPtr"; return t; }
                t.Children.Add(new ComponentRef { FileId = r.I32(), PathId = r.I64() });
            }
            if (!r.Can(12)) { t.Error = "father"; return t; }
            t.Father = new ComponentRef { FileId = r.I32(), PathId = r.I64() };
            t.ParseEnd = r.P;
        }
        catch (Exception ex) { t.Error = ex.GetType().Name; }
        return t;
    }
}

static class TransformMode
{
    public static void Run(string[] files)
    {
        int total = 0, parseOk = 0, tilesExact = 0;
        int goResolves = 0, fatherNullOrResolves = 0, childrenResolve = 0, childrenTotal = 0;
        int reciprocalFatherChild = 0, reciprocalChecked = 0;
        var errors = new Dictionary<string,int>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var byPathId = pf.Objects.ToDictionary(o => o.PathId);
            var parsed = new Dictionary<long, TransformInfo>();
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 4) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                long objEnd = objStart + o.ByteSize;
                total++;
                var t = TransformParser.Parse(b, objStart, objEnd);
                if (t.Error != null) { errors[t.Error] = errors.TryGetValue(t.Error, out var ec) ? ec + 1 : 1; continue; }
                parseOk++;
                parsed[o.PathId] = t;
                if (t.ParseEnd == objEnd) tilesExact++;
                if (t.GameObject.FileId == 0 && byPathId.ContainsKey(t.GameObject.PathId)) goResolves++;
                bool fatherOk = t.Father.FileId == 0 && (t.Father.PathId == 0 || byPathId.ContainsKey(t.Father.PathId));
                if (fatherOk) fatherNullOrResolves++;
                foreach (var c in t.Children)
                {
                    childrenTotal++;
                    if (c.FileId == 0 && byPathId.ContainsKey(c.PathId)) childrenResolve++;
                }
            }
            // Reciprocity: for every Transform with a non-null father in this file, does the father's
            // children list actually contain this Transform back?
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 4) continue;
                if (!parsed.TryGetValue(o.PathId, out var t) || t.Error != null) continue;
                if (t.Father.FileId != 0 || t.Father.PathId == 0) continue;
                reciprocalChecked++;
                if (parsed.TryGetValue(t.Father.PathId, out var fatherT) &&
                    fatherT.Children.Any(c => c.FileId == 0 && c.PathId == o.PathId))
                    reciprocalFatherChild++;
            }
        }
        Console.WriteLine($"Transform objects found: {total}");
        Console.WriteLine($"  parsed without structural error : {parseOk} of {total}");
        Console.WriteLine($"  parse lands exactly on object end : {tilesExact} of {parseOk}");
        Console.WriteLine($"  m_GameObject resolves to a real in-file object : {goResolves} of {parseOk}");
        Console.WriteLine($"  m_Father is null or resolves to a real in-file object : {fatherNullOrResolves} of {parseOk}");
        Console.WriteLine($"  m_Children entries resolving to a real in-file object : {childrenResolve} of {childrenTotal}");
        Console.WriteLine($"  reciprocity: father's m_Children actually lists this Transform back : {reciprocalFatherChild} of {reciprocalChecked}");
        if (errors.Count > 0) { Console.WriteLine("\nerrors:"); foreach (var kv in errors.OrderByDescending(x => x.Value)) Console.WriteLine($"   {kv.Key} x{kv.Value}"); }
    }

    // For a GameObject found by name filter, walk its Transform's children recursively and list every
    // component attached to each descendant GameObject (name, class, scriptId for MonoBehaviours).
    public static void WalkChildren(string[] files, string nameFilter, int maxDepth)
    {
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var byPathId = pf.Objects.ToDictionary(o => o.PathId);

            var goByPathId = new Dictionary<long, (string name, List<ComponentRef> components)>();
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 1) continue;
                long gs = pf.H.DataOffset + o.ByteOffset;
                var g = GameObjectParser.Parse(b, gs, gs + o.ByteSize);
                if (g.Error != null) continue;
                goByPathId[o.PathId] = (g.Name, g.Components);
            }

            var transformOf = new Dictionary<long, TransformInfo>();
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 4) continue;
                long ts = pf.H.DataOffset + o.ByteOffset;
                var t = TransformParser.Parse(b, ts, ts + o.ByteSize);
                if (t.Error != null) continue;
                transformOf[o.PathId] = t;
            }

            foreach (var (goPathId, (name, components)) in goByPathId)
            {
                if (!name.Contains(nameFilter, StringComparison.OrdinalIgnoreCase)) continue;
                var transformComp = components.FirstOrDefault(c => transformOf.ContainsKey(c.PathId));
                if (transformComp == null) { Console.WriteLine($"{Path.GetFileName(f)}: \"{name}\" (pathId={goPathId}) has no Transform"); continue; }
                Console.WriteLine($"{Path.GetFileName(f)}: \"{name}\" (pathId={goPathId})");
                PrintTree(transformComp.PathId, transformOf, goByPathId, pf, 0, maxDepth);
            }
        }
    }

    static void PrintTree(long transformPathId, Dictionary<long, TransformInfo> transformOf,
        Dictionary<long, (string name, List<ComponentRef> components)> goByPathId, ParsedFile pf, int depth, int maxDepth)
    {
        if (!transformOf.TryGetValue(transformPathId, out var t)) return;
        if (t.GameObject.FileId != 0 || !goByPathId.TryGetValue(t.GameObject.PathId, out var go)) return;
        var indent = new string(' ', depth * 2);
        Console.Write($"{indent}- \"{go.name}\" components: ");
        Console.WriteLine(string.Join(", ", go.components.Select(c => DescribeComponent(c, pf))));
        if (depth >= maxDepth) return;
        foreach (var child in t.Children)
        {
            if (child.FileId != 0) continue;
            PrintTree(child.PathId, transformOf, goByPathId, pf, depth + 1, maxDepth);
        }
    }

    static string DescribeComponent(ComponentRef c, ParsedFile pf)
    {
        if (c.FileId != 0) return "<external>";
        var obj = pf.Objects.FirstOrDefault(o => o.PathId == c.PathId);
        if (obj == null || obj.TypeId < 0 || obj.TypeId >= pf.Types.Count) return "?";
        var te = pf.Types[obj.TypeId];
        string cls = Types.Known.TryGetValue(te.ClassId, out var n) ? n : te.ClassId.ToString();
        if (te.ClassId == 114 && te.ScriptId != null) cls += $"(scriptId={BitConverter.ToString(te.ScriptId).Replace("-", "")},size={obj.ByteSize})";
        return cls;
    }
}
