// Install probes: the assertion-free "census" and "print" tests that used to sit in tests/ (plan 759, slice 2).
// They print what the install holds; a test asserts something, an instrument does not. Instrument only.
//   dotnet run --project docs/analysis-tools/installprobes -- <install-root> drag-cube-labels   (was DragCubeLabelCensus244Tests.Census, plan 244)
//   dotnet run --project docs/analysis-tools/installprobes -- <install-root> spawn-markers      (was FacilityLevels417Tests.SpawnMarkersByLevel_ProbeForThePlan, plan 417)
//   dotnet run --project docs/analysis-tools/installprobes -- <install-root> facility-gap       (was FacilitySeating510Tests.Print_the_gap_between_each_building_level_and_the_ground_plane, plan 510)
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Data.Scene;

if (args.Length < 2)
{
    Console.Error.WriteLine("usage: installprobes <install-root> <drag-cube-labels|spawn-markers|facility-gap>");
    return 2;
}
var root = args[0];
switch (args[1])
{
    case "drag-cube-labels": DragCubeLabels(root); break;
    case "spawn-markers": SpawnMarkers(root); break;
    case "facility-gap": FacilityGap(root); break;
    case "mod-census": ModCensus.Run(root); break;
    case "b9-census": B9Census.Run(root); break;
    case "contract-census": ContractCensus.Run(root, args.Length > 2 ? args[2] : null); break;
    case "contract-rank": ContractRank.Run(args[2]); break;
    default: Console.Error.WriteLine("unknown mode " + args[1]); return 2;
}
return 0;

// Every distinct drag-cube label set in PartDatabase.cfg, with counts and examples, and whether an earlier plan already drives it.
static void DragCubeLabels(string root)
{
    var handled = new HashSet<string>(StringComparer.Ordinal)
    {
        "Default",
        "PACKED|SEMIDEPLOYED|DEPLOYED",       // plan 050, chutes
        "Deployed|Retracted",                  // plan 111, gear
        "EXTENDED_A|EXTENDED_B|RETRACTED",     // plan 111, extendables
        "EXTENDED|RETRACTED",                  // plan 111
        "fullDeflectionNeg|fullDeflectionPos|neutral", // plan 125
        "A|B",                                 // plan 193
        "DEPLOY_A|DEPLOY_B",                   // plan 208
        "Clean|Fairing",                       // fairings
    };
    var cubesPath = Path.Combine(root, "PartDatabase.cfg");
    if (!File.Exists(cubesPath)) { Console.WriteLine("no PartDatabase.cfg"); return; }
    var cubes = DragCubeSet.ParseFile(cubesPath);
    var sets = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
    foreach (var part in cubes.Parts)
    {
        var labels = part.Cubes.Select(c => c.Label).Distinct().OrderBy(l => l, StringComparer.Ordinal);
        var key = string.Join("|", labels);
        if (!sets.TryGetValue(key, out var list)) sets[key] = list = new List<string>();
        list.Add(part.Url);
    }
    var multi = sets.Where(kv => kv.Key.Contains('|')).Sum(kv => kv.Value.Count);
    var open = sets.Where(kv => kv.Key.Contains('|') && !handled.Contains(kv.Key)).ToList();
    Console.WriteLine($"part entries {cubes.Parts.Count}; with more than one label {multi}; label sets {sets.Count}");
    foreach (var kv in sets.OrderByDescending(kv => kv.Value.Count))
    {
        var mark = !kv.Key.Contains('|') ? "single" : handled.Contains(kv.Key) ? "handled" : "OPEN";
        Console.WriteLine($"{kv.Value.Count,4}  {mark,-7}  {kv.Key}   e.g. {string.Join(", ", kv.Value.Take(3))}");
    }
    Console.WriteLine($"OPEN: {open.Sum(kv => kv.Value.Count)} entries in {open.Count} sets");
}

// The spawn-marker site offsets of the launch pad and the runway at each level.
static void SpawnMarkers(string root)
{
    var source = FacilitySiteSource.Open(root);
    if (source is null) { Console.WriteLine("no facility source"); return; }
    for (var tier = 1; tier <= 3; tier++)
    {
        var pad = source.TryGetSpawnMarkerSiteOffset("LaunchPad", tier, "LaunchPad_spawn", null, out var p);
        var e09 = source.TryGetSpawnMarkerSiteOffset("Runway", tier, "SpawnPoint", "End09", out var a);
        var e27 = source.TryGetSpawnMarkerSiteOffset("Runway", tier, "SpawnPoint", "End27", out var b);
        Console.WriteLine($"tier {tier}: pad {pad} {p}; End09 {e09} {a}; End27 {e27} {b}");
    }
}

// Where the base of each building's model stands against the space centre's ground plane (site-local y = 24.8, docs/17 section 5.3).
static void FacilityGap(string root)
{
    const double groundY = 24.8;
    var source = FacilitySiteSource.Open(root);
    if (source is null) { Console.WriteLine("no facility source"); return; }
    foreach (var node in source.Catalogue.Nodes)
    {
        if (node.Tiers is null)
            continue;
        for (int level = 1; level <= 3; level++)
        {
            var result = source.Extract(FacilitySelection.ChosenTierRef(node, level));
            if (result.RootNode is null)
                continue;
            var (minY, where) = LowestVertex(result.RootNode);
            var gap = node.LocalPosition.Y + minY * node.LocalScale.Y - groundY;
            Console.WriteLine($"{node.Name,-24} level {level}: node y {node.LocalPosition.Y:F3}, lowest vertex {minY:F3} ({where}), gap to ground {gap:F3} m");
        }
    }
}

static (double MinY, string Where) LowestVertex(ObjectNode root)
{
    double min = double.MaxValue;
    string where = "";
    void Visit(ObjectNode node, double[] parent)
    {
        if (!node.IsActive)
            return;
        var world = ReferenceEquals(node, root) || node.StaticBatchWindow is not null ? Identity() : Mul(parent, Trs(node.Position, node.Rotation, node.Scale));
        foreach (var mesh in node.Meshes)
        {
            var p = mesh.Positions;
            for (int i = 0; i + 2 < p.Length; i += 3)
            {
                var y = world[1] * p[i] + world[5] * p[i + 1] + world[9] * p[i + 2] + world[13];
                if (y < min)
                {
                    min = y;
                    where = node.Name;
                }
            }
        }
        foreach (var child in node.Children)
            Visit(child, world);
    }
    Visit(root, Identity());
    return (min, where);
}

static double[] Identity() => new double[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };

// Column-major 4x4: translation * rotation * scale.
static double[] Trs(float[] pos, float[] rot, float[] scale)
{
    double x = rot[0], y = rot[1], z = rot[2], w = rot[3];
    double sx = scale[0], sy = scale[1], sz = scale[2];
    return new double[]
    {
        (1 - 2 * (y * y + z * z)) * sx, (2 * (x * y + z * w)) * sx, (2 * (x * z - y * w)) * sx, 0,
        (2 * (x * y - z * w)) * sy, (1 - 2 * (x * x + z * z)) * sy, (2 * (y * z + x * w)) * sy, 0,
        (2 * (x * z + y * w)) * sz, (2 * (y * z - x * w)) * sz, (1 - 2 * (x * x + y * y)) * sz, 0,
        pos[0], pos[1], pos[2], 1,
    };
}

static double[] Mul(double[] a, double[] b)
{
    var r = new double[16];
    for (int c = 0; c < 4; c++)
        for (int rw = 0; rw < 4; rw++)
        {
            double s = 0;
            for (int k = 0; k < 4; k++)
                s += a[k * 4 + rw] * b[c * 4 + k];
            r[c * 4 + rw] = s;
        }
    return r;
}
