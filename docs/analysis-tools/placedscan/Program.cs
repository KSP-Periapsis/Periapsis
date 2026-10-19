// placedscan <install root> <mode> [args]  -- instrument for docs/17 section 13 (plan 346): the placed surface objects of sharedassets9.assets.
//   list                      every placed record: body, name, placement mode, stored vector / triple, offset, heading, transform, children
//   fields [name [body]]      the 0C1973EC record bytes as int/float words, or (no name) a per-offset variation table per length family
//   ground                    each static record's place against the sampler's ground height (the Transform-placed ones are the oracle)
//   tree <name>               the extracted object tree of a record: transforms, meshes, colliders (trigger flag), active flag
//   extent <name> <mesh> <y>  vertices of the meshes whose node name contains <mesh>, composed to the record's root: bounds and the principal axis in x-z
//   widths <name> <mesh> <y> <ox> <oz> <ax> <az> [step]  bins of the vertices above y along the axis (ax, az) from (ox, oz): the extent across it
//   markers <regex>           nodes whose name matches, with their composed pose in each record's root
// The tool reads the install; nothing it prints is game content. Numbers print with the invariant culture (a decimal comma made a tuple unreadable in docs/17 section 12).
using Periapsis.Data.Model;
using Periapsis.Data.Scene;
using System.Text.RegularExpressions;

System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
var install = args[0];
var mode = args.Length > 1 ? args[1] : "list";
var data = Path.Combine(install, "KSP_x64_Data");
var path = Path.Combine(data, "sharedassets9.assets");
var sf = SerializedFile.Open(path);

if (mode == "list")
{
    foreach (var r in SurfaceObjectCatalogue.ReadAll(sf).Where(r => !r.IsPrefabRoot).OrderBy(r => r.BodyName).ThenBy(r => r.Name))
    {
        var g = r.Geodetic;
        Console.WriteLine($"{r.BodyName,-7} {r.Name,-26} {(r.IsStaticObject ? "static" : "geo   ")} {r.Placement,-15} act={r.IsActive} "
            + $"dir={(r.DirectionVector is { } d ? $"({d.X:F0},{d.Y:F0},{d.Z:F0})" : "-")} off={r.RadialOffsetMetres:F3} ang={r.FinalAngleDegrees:F2} "
            + $"geo={(g is { } q ? $"{q.Latitude:F6},{q.Longitude:F6},{q.Altitude:F1}" : "-")} pos=({r.LocalPosition.X:F1},{r.LocalPosition.Y:F1},{r.LocalPosition.Z:F1}) scale={r.LocalScale.X:F2} kids={string.Join("|", r.ChildNames)}");
    }
    return;
}

if (mode == "fields")
{
    var script = Convert.FromHexString("0C1973EC2A24A94F288A1D3586AE9978");
    var h = SceneHierarchy.Build(sf);
    var rows = new List<(string Name, string Body, byte[] Bytes, int Start)>();
    foreach (var (obj, _) in sf.EnumerateByClassId(114))
    {
        var t = sf.Types[obj.TypeId];
        if (t.ScriptId == null || !t.ScriptId.AsSpan().SequenceEqual(script)) continue;
        var b = sf.ReadObjectBytes(obj);
        var go = h.GetGameObjectOfComponent(obj.PathId);
        var tr = h.GetTransformOfGameObject(h.GetGameObjectPathIdOfComponent(obj.PathId)!.Value);
        var body = tr != null && tr.Father.PathId != 0 ? h.GameObjectsByPathId[h.TransformsByPathId[tr.Father.PathId].GameObject.PathId].Name : "-";
        // MonoBehaviour base: PPtr(12) enabled(4) PPtr(12) then the aligned name string; the script's own data follows.
        var p = 28;
        var nl = BitConverter.ToInt32(b, p); p += 4 + nl; p = (p + 3) & ~3;
        rows.Add((go!.Name, body, b, p));
    }
    if (args.Length > 2)
    {
        foreach (var r in rows.Where(r => r.Name == args[2] && (args.Length < 4 || r.Body == args[3])))
        {
            Console.WriteLine($"== {r.Name} < {r.Body} customLen={r.Bytes.Length - r.Start}");
            for (var o = r.Start; o + 4 <= r.Bytes.Length; o += 4)
                Console.WriteLine($"  +{o - r.Start,4} int={BitConverter.ToInt32(r.Bytes, o),11} f={BitConverter.ToSingle(r.Bytes, o):G7}");
        }
        return;
    }
    foreach (var family in rows.GroupBy(r => r.Bytes.Length - r.Start))
    {
        Console.WriteLine($"## customLen {family.Key}: {string.Join(", ", family.Select(r => r.Name + "<" + r.Body))}");
        for (var o = 0; o + 4 <= family.Key; o += 4)
        {
            if (family.Select(r => BitConverter.ToInt32(r.Bytes, r.Start + o)).Distinct().Count() < 2) continue;
            Console.WriteLine($"  +{o,4} : " + string.Join(" | ", family.Select(r => BitConverter.ToInt32(r.Bytes, r.Start + o).ToString())));
        }
    }
    return;
}

if (mode == "ground")
{
    var catalogue = BodyElevationCatalog.Load(install);
    var sampler = catalogue!.Sampler;
    var radii = new Dictionary<string, double> { ["Kerbin"] = 600000, ["Mun"] = 200000, ["Minmus"] = 60000, ["Duna"] = 320000, ["Ike"] = 130000, ["Dres"] = 138000, ["Eeloo"] = 210000, ["Laythe"] = 500000, ["Vall"] = 300000, ["Tylo"] = 600000, ["Bop"] = 65000, ["Eve"] = 700000, ["Gilly"] = 13000, ["Pol"] = 44000, ["Moho"] = 250000 };
    foreach (var r in SurfaceObjectCatalogue.ReadAll(sf).Where(r => !r.IsPrefabRoot && r.IsStaticObject && r.Name != "Randolith").OrderBy(r => r.BodyName))
    {
        double x, y, z;
        if (r.Placement == SurfaceObjectPlacement.Transform) (x, y, z) = (r.LocalPosition.X, r.LocalPosition.Y, r.LocalPosition.Z);
        else (x, y, z) = (r.DirectionVector!.Value.X, r.DirectionVector!.Value.Y, r.DirectionVector!.Value.Z);
        var mag = Math.Sqrt(x * x + y * y + z * z);
        var ok = sampler.TryGetElevationMetres(r.BodyId, Math.Asin(y / mag), Math.Atan2(x, z), out var h);
        Console.WriteLine($"{r.BodyName,-7}{r.Name,-18}{r.Placement,-16} |v|-R={mag - radii[r.BodyName],9:F1} sampler={(ok ? h.ToString("F1") : "n/a"),8} offset={r.RadialOffsetMetres,6:F2}");
    }
    return;
}

var extractor = new FacilityModelExtractor(data, path, sf, new AssetWorkspace(data));
FacilityModelResult Extract(string name) =>
    extractor.Extract(SurfaceObjectCatalogue.ReadAll(sf).First(r => r.Name == name && !r.IsPrefabRoot).GameObjectPathId);

if (mode == "shaderstates")
{
    // shaderstates <name-regex>  one line per pass of the matching player-file shaders: pass name, blend factors (src dst), z write / test, cull, tags, subshader tags (plan 354).
    string V(object? o) => o is Periapsis.Data.Shaders.TypeTreeStruct t ? (t.Fields.FirstOrDefault(f => f.Key == "val").Value?.ToString() ?? "?") : o?.ToString() ?? "?";
    string Tags(object? map)
    {
        if (map is not Periapsis.Data.Shaders.TypeTreeStruct ts) return "";
        foreach (var f in ts.Fields)
            if (f.Value is Periapsis.Data.Shaders.TypeTreeMap m)
                return string.Join(",", m.Pairs.Select(p => $"{p.Key}={p.Value}"));
        return "";
    }
    var rx2 = new Regex(args[2]);
    foreach (var (name, file, pathId, parsed) in Periapsis.Data.Shaders.ShaderBundleBuilder.ReadParsedShaders(install).Where(s => rx2.IsMatch(s.Name)).OrderBy(s => s.Name))
    {
        var subs = (System.Collections.IList)parsed["m_SubShaders"]!;
        foreach (Periapsis.Data.Shaders.TypeTreeStruct sub in subs)
        {
            var subTags = Tags(sub.Fields.FirstOrDefault(f => f.Key == "m_Tags").Value);
            var passes = (System.Collections.IList)sub["m_Passes"]!;
            var lines = new List<string>();
            foreach (Periapsis.Data.Shaders.TypeTreeStruct pass in passes)
            {
                var st = (Periapsis.Data.Shaders.TypeTreeStruct)pass["m_State"]!;
                var b = (Periapsis.Data.Shaders.TypeTreeStruct)st["rtBlend0"]!;
                lines.Add($"{V(st["m_Name"])}[{V(b["srcBlend"])}>{V(b["destBlend"])} zw={V(st["zWrite"])} zt={V(st["zTest"])} cull={V(st["culling"])} tags={Tags(pass.Fields.FirstOrDefault(f => f.Key == "m_Tags").Value) + Tags(st.Fields.FirstOrDefault(f => f.Key == "m_Tags").Value)}]");
            }
            Console.WriteLine($"{name} sub[{subTags}] {string.Join(" ", lines)}");
        }
    }
    return;
}

if (mode == "shaderprops")
{
    // shaderprops <name-regex>  one line per matching player-file shader: its property sheet in declared order, name:type (plan 400; type 0 colour, 1 vector, 2 float, 3 range, 4 texture).
    var rxp = new Regex(args[2]);
    foreach (var (name, file, pathId, parsed) in Periapsis.Data.Shaders.ShaderBundleBuilder.ReadParsedShaders(install).Where(s => rxp.IsMatch(s.Name)).OrderBy(s => s.Name))
    {
        var props = new List<string>();
        if (parsed["m_PropInfo"] is Periapsis.Data.Shaders.TypeTreeStruct pi && pi["m_Props"] is System.Collections.IList list)
            foreach (var e in list.OfType<Periapsis.Data.Shaders.TypeTreeStruct>())
                props.Add($"{e["m_Name"]}:{e["m_Type"]}");
        Console.WriteLine($"{name}	{string.Join(" ", props)}");
    }
    return;
}

if (mode == "oldpairs")
{
    // oldpairs  main textures that an old-format material and a named-format material both use (plan 400): the same surface in both forms, with each one's values.
    var olds = new Dictionary<string, List<string>>();
    var named = new Dictionary<string, List<string>>();
    foreach (var f in Directory.EnumerateFiles(Path.Combine(install, "GameData"), "*.mu", SearchOption.AllDirectories))
    {
        ModelExtract m;
        try { m = MuMeshExtractor.ExtractFile(f); } catch { continue; }
        foreach (var mat in m.Materials)
        {
            if (mat.MainTexIndex is not int ti || ti < 0 || ti >= m.TextureRefs.Count) continue;
            var key = Path.GetFileNameWithoutExtension(m.TextureRefs[ti]);
            var line = $"{Path.GetFileName(f)} {mat.Name} [{mat.ShaderName ?? ("idx" + mat.ShaderIndex)}] " + string.Join(" ", mat.Properties.Where(p => p.Kind != MaterialPropertyKind.Texture).Select(p => $"{p.Name}=({string.Join(",", p.Floats!.Select(v => v.ToString("0.###")))})"));
            var d = mat.ShaderIndex is not null ? olds : named;
            if (!d.TryGetValue(key, out var l)) d[key] = l = new();
            l.Add(line);
        }
    }
    foreach (var key in olds.Keys.Where(named.ContainsKey).OrderBy(k => k))
    {
        Console.WriteLine($"== {key}");
        foreach (var l in olds[key].Take(3)) Console.WriteLine("  OLD " + l);
        foreach (var l in named[key].Take(3)) Console.WriteLine("  NEW " + l);
    }
    return;
}

if (mode == "oldmat")
{
    // oldmat  over every GameData .mu: per old-format shader index the property value statistics and sample material names; per named shader the declared property order (plan 400).
    var byIndex = new SortedDictionary<int, List<Periapsis.Data.Model.MaterialData>>();
    var byName = new SortedDictionary<string, (int Count, HashSet<string> Orders)>();
    var files = 0;
    foreach (var f in Directory.EnumerateFiles(Path.Combine(install, "GameData"), "*.mu", SearchOption.AllDirectories))
    {
        ModelExtract m;
        try { m = MuMeshExtractor.ExtractFile(f); } catch { continue; }
        files++;
        foreach (var mat in m.Materials)
        {
            if (mat.ShaderIndex is int ix) { if (!byIndex.TryGetValue(ix, out var l)) byIndex[ix] = l = new(); l.Add(mat); }
            else if (mat.ShaderName is { } n)
            {
                var order = string.Join(" ", mat.Properties.Select(p => p.Name));
                byName.TryGetValue(n, out var e);
                e.Orders ??= new();
                e.Orders.Add(order);
                byName[n] = (e.Count + 1, e.Orders);
            }
        }
    }
    Console.WriteLine($"models {files}");
    if (args.Length > 2)
    {
        // oldmat <index|shader-substring>  every material of that old index, or named with that shader, one line each with its values
        foreach (var f in Directory.EnumerateFiles(Path.Combine(install, "GameData"), "*.mu", SearchOption.AllDirectories))
        {
            ModelExtract m;
            try { m = MuMeshExtractor.ExtractFile(f); } catch { continue; }
            foreach (var mat in m.Materials.Where(x => (x.ShaderIndex?.ToString() == args[2]) || (x.ShaderName?.Contains(args[2]) ?? false)))
                Console.WriteLine($"{Path.GetFileName(f)} v{m.Version} {mat.Name} [{mat.ShaderName ?? ("idx" + mat.ShaderIndex)}] " + string.Join(" ", mat.Properties.Select(p => p.Kind == MaterialPropertyKind.Texture ? $"{p.Name}=tex{p.TextureIndex}" : $"{p.Name}=({string.Join(",", p.Floats!.Select(v => v.ToString("0.###")))})")));
        }
        return;
    }
    foreach (var (ix, list) in byIndex)
    {
        Console.WriteLine($"index {ix}: {list.Count} materials; names {string.Join(", ", list.Select(x => x.Name).Distinct().Take(8))}");
        var props = list[0].Properties;
        for (var k = 0; k < props.Count; k++)
        {
            var kind = props[k].Kind;
            if (kind == MaterialPropertyKind.Texture)
            {
                var none = list.Count(x => x.Properties[k].TextureIndex is null);
                Console.WriteLine($"   {props[k].Name} texture: none in {none} of {list.Count}");
                continue;
            }
            var width = kind == MaterialPropertyKind.Color ? 4 : 1;
            for (var c = 0; c < width; c++)
            {
                var v = list.Select(x => x.Properties[k].Floats![c]).OrderBy(x => x).ToArray();
                Console.WriteLine($"   {props[k].Name}[{c}] min {v[0]:F3} median {v[v.Length / 2]:F3} max {v[^1]:F3} distinct {v.Distinct().Count()}");
            }
        }
    }
    foreach (var (n, e) in byName)
        Console.WriteLine($"named {n}: {e.Count}; orders {string.Join(" | ", e.Orders.Take(4))}");
    return;
}

if (mode == "shaderdump")
{
    // shaderdump <name-substring> [depth]  the m_ParsedForm of the player-file shaders whose name contains the text, as a tree down to `depth` (plan 354).
    var depth = args.Length > 3 ? int.Parse(args[3]) : 6;
    void Dump(object? v, string name, int d, int level)
    {
        var pad = new string(' ', level * 2);
        switch (v)
        {
            case Periapsis.Data.Shaders.TypeTreeStruct st:
                Console.WriteLine($"{pad}{name} {{");
                if (d > 0) foreach (var f in st.Fields) Dump(f.Value, f.Key, d - 1, level + 1);
                Console.WriteLine($"{pad}}}");
                break;
            case System.Collections.IList list when v is not byte[]:
                Console.WriteLine($"{pad}{name}[{list.Count}]");
                if (d > 0) { var i = 0; foreach (var e in list) Dump(e, $"[{i++}]", d - 1, level + 1); }
                break;
            default:
                Console.WriteLine($"{pad}{name} = {(v is byte[] b ? "bytes(" + b.Length + ")" : v)}");
                break;
        }
    }
    foreach (var (name, file, pathId, parsed) in Periapsis.Data.Shaders.ShaderBundleBuilder.ReadParsedShaders(install).Where(s => s.Name.Contains(args[2])))
    {
        Console.WriteLine($"=== {name} ({file}#{pathId})");
        Dump(parsed, "m_ParsedForm", depth, 0);
    }
    return;
}

if (mode == "materials")
{
    // materials [name-regex]  every material of every placed object: shader, family, whether each texture property resolves, and the mesh facts that decide how it is drawn (plan 354).
    var rx = new Regex(args.Length > 2 ? args[2] : ".*");
    var total = 0; var unresolved = 0; var noShader = 0;
    foreach (var rec in SurfaceObjectCatalogue.ReadAll(sf).Where(r => !r.IsPrefabRoot && rx.IsMatch(r.Name)).OrderBy(r => r.BodyName).ThenBy(r => r.Name))
    {
        var res = Extract(rec.Name);
        Console.WriteLine($"## {rec.BodyName} {rec.Name}");
        void Walk(ObjectNode n, string path)
        {
            var p2 = path + "/" + n.Name;
            if (res.MaterialsByGoName.TryGetValue(n.Name, out var entries))
            {
                var vis = n.Meshes.Where(m => !m.IsCollision).ToList();
                Console.WriteLine($"  {p2} meshes={vis.Count} v={vis.Sum(m => m.VertexCount)} subs={vis.Sum(m => m.Submeshes.Count)} uv0={(vis.Count > 0 && vis.All(m => m.Uv0 != null) ? "y" : vis.Count == 0 ? "-" : "N")} active={n.IsActive}");
                foreach (var vm in vis)
                {
                    for (var si = 0; si < vm.Submeshes.Count; si++)
                    {
                        var ix = vm.Submeshes[si].Indices;
                        string col = "colors=none";
                        if (vm.Colors is { Length: > 0 } cl && ix.Length > 0)
                        {
                            double r = 0, g = 0, b = 0, a = 0; foreach (var i in ix) { r += cl[i * 4]; g += cl[i * 4 + 1]; b += cl[i * 4 + 2]; a += cl[i * 4 + 3]; }
                            col = $"vcol mean=({r / ix.Length:0.00},{g / ix.Length:0.00},{b / ix.Length:0.00},{a / ix.Length:0.00})";
                        }
                        double minY = 1e9, maxY = -1e9, minX = 1e9, maxX = -1e9, minZ = 1e9, maxZ = -1e9, area = 0;
                        foreach (var i in ix) { var py = vm.Positions[i * 3 + 1]; minY = Math.Min(minY, py); maxY = Math.Max(maxY, py); minX = Math.Min(minX, vm.Positions[i * 3]); maxX = Math.Max(maxX, vm.Positions[i * 3]); minZ = Math.Min(minZ, vm.Positions[i * 3 + 2]); maxZ = Math.Max(maxZ, vm.Positions[i * 3 + 2]); }
                        for (var t = 0; t + 2 < ix.Length; t += 3)
                        {
                            double ax = vm.Positions[ix[t + 1] * 3] - vm.Positions[ix[t] * 3], az = vm.Positions[ix[t + 1] * 3 + 2] - vm.Positions[ix[t] * 3 + 2], bx = vm.Positions[ix[t + 2] * 3] - vm.Positions[ix[t] * 3], bz = vm.Positions[ix[t + 2] * 3 + 2] - vm.Positions[ix[t] * 3 + 2];
                            area += Math.Abs(ax * bz - az * bx) / 2;
                        }
                        Console.WriteLine($"      sub{si}: {ix.Length / 3} tris {col} y=[{minY:0.0},{maxY:0.0}] x=[{minX:0},{maxX:0}] z=[{minZ:0},{maxZ:0}] area(xz)={area:0}");
                    }
                }
                foreach (var e in entries)
                {
                    total++;
                    var props = new List<string>();
                    foreach (var pr in e.Material.Properties)
                    {
                        if (pr.Kind == MaterialPropertyKind.Texture && pr.TextureIndex is int ti)
                        {
                            var ptr = ti < e.TexturePPtrs.Count ? e.TexturePPtrs[ti] : (0, 0L);
                            var ok = ptr != (0, 0L) && res.TextureReferences.ContainsKey(FacilityModelExtractor.TextureRefKey.For(ptr.Item1, ptr.Item2));
                            if (!ok) unresolved++;
                            var where = ok ? "ok:" + FacilityTextureDecoder.TextureName(res.TextureReferences[FacilityModelExtractor.TextureRefKey.For(ptr.Item1, ptr.Item2)]) + "#" + res.TextureReferences[FacilityModelExtractor.TextureRefKey.For(ptr.Item1, ptr.Item2)].PPtr.PathId : ptr == (0, 0L) ? "NULL" : "UNRESOLVED";
                            props.Add(pr.Name + "=" + where + " st=(" + string.Join(",", pr.Floats!.Select(f => f.ToString("0.##"))) + ")");
                        }
                        else if (pr.Kind == MaterialPropertyKind.Color && pr.Floats is { Length: >= 4 } c)
                            props.Add($"{pr.Name}=({c[0]:0.##},{c[1]:0.##},{c[2]:0.##},{c[3]:0.##})");
                        else if (pr.Floats is { Length: >= 1 } fl)
                            props.Add($"{pr.Name}={fl[0]:0.###}");
                    }
                    if (e.Material.ShaderName is null) noShader++;
                    Console.WriteLine($"    mat '{e.Material.Name}' shader='{e.Material.ShaderName ?? "?"}' family={e.Material.Family} {string.Join(" ", props)}");
                }
            }
            foreach (var k in n.Children) Walk(k, p2);
        }
        Walk(res.RootNode!, "");
    }
    // The failure classes (plan 354), over the materials printed above: how the old builder drew a material against how the shared rule draws it.
    static string OldDraw(Periapsis.Data.Model.MaterialData m)
    {
        if (m.Name?.Contains("decal", StringComparison.OrdinalIgnoreCase) == true) return "decal";
        if (m.Properties.Any(p => p.Name == "_TintColor")) return "glow";
        var cut = m.Properties.Any(p => p.Name == "_Cutoff");
        if (cut && (m.ShaderName is null || m.Family == Periapsis.Data.Model.MaterialFamily.Cutout)) return "cutout";
        if (m.Family == Periapsis.Data.Model.MaterialFamily.Transparent) return "alpha";
        return "opaque";
    }
    var changes = new Dictionary<string, int>();
    var tiled = 0; var mats = 0; var mainTexNull = 0;
    foreach (var rec in SurfaceObjectCatalogue.ReadAll(sf).Where(r => !r.IsPrefabRoot && rx.IsMatch(r.Name)))
    {
        foreach (var kv in Extract(rec.Name).MaterialsByGoName)
        foreach (var e in kv.Value)
        {
            mats++;
            var o = OldDraw(e.Material); var n = SceneryMaterialRules.DrawOf(e.Material).ToString().ToLowerInvariant();
            var o2 = o is "glow" ? "additive" : o is "decal" ? "decalblend" : o;
            if (o2 != n) { var key = $"{e.Material.ShaderName}: old {o} -> new {n}"; changes[key] = changes.GetValueOrDefault(key) + 1; }
            var t = SceneryMaterialRules.TilingOf(e.Material, "_MainTex");
            if (t != (1f, 1f, 0f, 0f)) tiled++;
            if (e.Material.Properties.Any(p => p.Name == "_MainTex" && p.Kind == MaterialPropertyKind.Texture) && !(e.TexturePPtrs.Count > 0 && e.Material.MainTexIndex is int mi && mi < e.TexturePPtrs.Count && e.TexturePPtrs[mi] != (0, 0L))) mainTexNull++;
        }
    }
    Console.WriteLine($"CLASSES (per material entry, with repeats; {mats} entries): draw mode changed {changes.Values.Sum()}; non-unit _MainTex tiling now applied {tiled}; _MainTex bound to nothing {mainTexNull}");
    foreach (var kv in changes.OrderByDescending(k => k.Value)) Console.WriteLine($"  {kv.Value,4}  {kv.Key}");
    Console.WriteLine($"TOTAL materials={total} unresolved-or-null textures={unresolved} materials without a shader name={noShader}");
    return;
}

if (mode == "tree")
{
    void Walk(ObjectNode n, int depth)
    {
        var col = (n.HasMeshCollider ? "M" : "")
            + (n.BoxCollider is { } b ? $"B{(b.Common.IsTrigger ? "T" : "")}({b.SizeX:F1},{b.SizeY:F1},{b.SizeZ:F1})c({b.CenterX:F1},{b.CenterY:F1},{b.CenterZ:F1})" : "")
            + (n.CapsuleCollider is { } c ? $"C{(c.Common.IsTrigger ? "T" : "")}(r{c.Radius:F1},h{c.Height:F1},dir{c.Direction})" : "");
        Console.WriteLine($"{new string(' ', depth * 2)}{n.Name} p=({n.Position[0]:F2},{n.Position[1]:F2},{n.Position[2]:F2}) s=({n.Scale[0]:F2},{n.Scale[1]:F2},{n.Scale[2]:F2}) active={n.IsActive} meshes=[{string.Join(",", n.Meshes.Select(m => m.VertexCount + "v" + (m.IsCollision ? "col" : "")))}] col={col}");
        foreach (var k in n.Children) Walk(k, depth + 1);
    }
    Walk(Extract(args[2]).RootNode!, 0);
    return;
}

// 3x4 matrices (three columns of three, then the translation) down the tree.
static double[] Compose(double[] p, ObjectNode n)
{
    double x = n.Rotation[0], y = n.Rotation[1], z = n.Rotation[2], w = n.Rotation[3];
    double[] r = { 1 - 2 * (y * y + z * z), 2 * (x * y + z * w), 2 * (x * z - y * w), 2 * (x * y - z * w), 1 - 2 * (x * x + z * z), 2 * (y * z + x * w), 2 * (x * z + y * w), 2 * (y * z - x * w), 1 - 2 * (x * x + y * y) };
    for (var c = 0; c < 3; c++) for (var i = 0; i < 3; i++) r[c * 3 + i] *= n.Scale[c];
    var o = new double[12];
    for (var c = 0; c < 3; c++) for (var i = 0; i < 3; i++) o[c * 3 + i] = p[i] * r[c * 3] + p[3 + i] * r[c * 3 + 1] + p[6 + i] * r[c * 3 + 2];
    for (var i = 0; i < 3; i++) o[9 + i] = p[9 + i] + p[i] * n.Position[0] + p[3 + i] * n.Position[1] + p[6 + i] * n.Position[2];
    return o;
}
var identity = new[] { 1.0, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0 };

if (mode == "extent")
{
    var points = new List<(double X, double Y, double Z)>();
    void Walk(ObjectNode n, double[] parent, bool root)
    {
        var w = root ? parent : Compose(parent, n);
        if (n.Name.Contains(args[3]))
        {
            foreach (var m in n.Meshes)
                for (var i = 0; i + 2 < m.Positions.Length; i += 3)
                {
                    double x = m.Positions[i], y = m.Positions[i + 1], z = m.Positions[i + 2];
                    points.Add((w[0] * x + w[3] * y + w[6] * z + w[9], w[1] * x + w[4] * y + w[7] * z + w[10], w[2] * x + w[5] * y + w[8] * z + w[11]));
                }
        }
        foreach (var k in n.Children) Walk(k, w, false);
    }
    Walk(Extract(args[2]).RootNode!, identity, true);
    var yMin = double.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture);
    var flat = points.Where(q => q.Y > yMin).ToList();
    Console.WriteLine($"{points.Count} vertices, {flat.Count} above y>{yMin}: x {flat.Min(q => q.X):F0}..{flat.Max(q => q.X):F0} y {flat.Min(q => q.Y):F1}..{flat.Max(q => q.Y):F1} z {flat.Min(q => q.Z):F0}..{flat.Max(q => q.Z):F0}");
    double mx = flat.Average(q => q.X), mz = flat.Average(q => q.Z);
    double sxx = flat.Average(q => (q.X - mx) * (q.X - mx)), szz = flat.Average(q => (q.Z - mz) * (q.Z - mz)), sxz = flat.Average(q => (q.X - mx) * (q.Z - mz));
    var angle = 0.5 * Math.Atan2(2 * sxz, sxx - szz);
    Console.WriteLine($"centre ({mx:F1},{mz:F1}); principal axis {angle * 180 / Math.PI:F2} deg from +x toward +z; median y {flat.OrderBy(q => q.Y).ElementAt(flat.Count / 2).Y:F2}");
    return;
}

if (mode == "widths")
{
    // widths <name> <mesh> <yMin> <originX> <originZ> <axisX> <axisZ> [step]: the extent across an axis, in bins along it (a runway shows as a long run of one narrow width).
    var inv = System.Globalization.CultureInfo.InvariantCulture;
    double Arg(int i) => double.Parse(args[i], inv);
    var pts = new List<(double X, double Z)>();
    void Collect(ObjectNode n, double[] parent, bool root)
    {
        var w = root ? parent : Compose(parent, n);
        if (n.Name.Contains(args[3]))
            foreach (var m in n.Meshes)
                for (var i = 0; i + 2 < m.Positions.Length; i += 3)
                {
                    double x = m.Positions[i], y = m.Positions[i + 1], z = m.Positions[i + 2];
                    if (w[1] * x + w[4] * y + w[7] * z + w[10] > Arg(4))
                        pts.Add((w[0] * x + w[3] * y + w[6] * z + w[9], w[2] * x + w[5] * y + w[8] * z + w[11]));
                }
        foreach (var k in n.Children) Collect(k, w, false);
    }
    Collect(Extract(args[2]).RootNode!, identity, true);
    var (ox, oz, ax, az) = (Arg(5), Arg(6), Arg(7), Arg(8));
    var step = args.Length > 9 ? Arg(9) : 50.0;
    var along = pts.Select(p => ((p.X - ox) * ax + (p.Z - oz) * az, (p.X - ox) * -az + (p.Z - oz) * ax)).ToList();
    for (var a = Math.Floor(along.Min(p => p.Item1) / step) * step; a <= along.Max(p => p.Item1); a += step)
    {
        var bin = along.Where(p => p.Item1 >= a && p.Item1 < a + step).Select(p => p.Item2).ToList();
        Console.WriteLine(bin.Count == 0 ? $"  along {a,6:F0}: none" : $"  along {a,6:F0}: across {bin.Min(),6:F0} .. {bin.Max(),6:F0}  width {bin.Max() - bin.Min(),4:F0}  ({bin.Count} vertices)");
    }
    return;
}

if (mode == "markers")
{
    var pattern = new Regex(args[2], RegexOptions.IgnoreCase);
    foreach (var r in SurfaceObjectCatalogue.ReadAll(sf).Where(r => !r.IsPrefabRoot).OrderBy(r => r.BodyName).ThenBy(r => r.Name))
    {
        var hits = new List<string>();
        void Walk(ObjectNode n, double[] parent, bool root, string at)
        {
            var w = root ? parent : Compose(parent, n);
            if (pattern.IsMatch(n.Name))
                hits.Add($"{at}/{n.Name} at ({w[9]:F2},{w[10]:F2},{w[11]:F2}) x-axis=({w[0]:F2},{w[1]:F2},{w[2]:F2}) z-axis=({w[6]:F2},{w[7]:F2},{w[8]:F2})");
            foreach (var k in n.Children) Walk(k, w, false, at + "/" + n.Name);
        }
        Walk(extractor.Extract(r.GameObjectPathId).RootNode!, identity, true, "");
        if (hits.Count == 0) continue;
        Console.WriteLine($"{r.BodyName,-7}{r.Name}");
        foreach (var h in hits) Console.WriteLine("    " + h);
    }
    return;
}
Console.WriteLine("unknown mode " + mode);
