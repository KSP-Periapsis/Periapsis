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
