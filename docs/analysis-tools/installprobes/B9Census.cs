// Instrument only (plan 1390). Census of the part switch (B9) modules, subtypes and features of an install, with what is implemented and what a patched subtype does.
//   dotnet run --project docs/analysis-tools/installprobes -- <install-root> b9-census
using Periapsis.Data.Config;
using Periapsis.Data.Content;
using Periapsis.Data.Parts;

static class B9Census
{
    // The subtype keys and nodes plans 673/678/679 read.
    static readonly HashSet<string> BeforeKeys = new(StringComparer.Ordinal)
    {
        "name", "title", "tankType", "transform", "addedMass", "addedCost", "volumeAddedToParent", "percentFilled", "defaultSubtypePriority",
        "TEXTURE", "MATERIAL", "NODE", "RESOURCE",
    };
    // Plan 1390 adds.
    static readonly HashSet<string> AfterKeys = new(StringComparer.Ordinal)
    {
        "MODULE", "maxTemp", "skinMaxTemp", "crashTolerance", "breakingForce", "breakingTorque", "upgradeRequired", "node", "attachNode", "stackSymmetry",
    };
    // Shown by the original's part menu only; no effect on the simulation.
    static readonly HashSet<string> MenuOnly = new(StringComparer.Ordinal)
    {
        "descriptionSummary", "descriptionDetail", "primaryColor", "secondaryColor",
    };

    static string Key(ConfigElement e) => e is ConfigPair p ? p.Key : ((ConfigNode)e).Name;

    public static void Run(string root)
    {
        var db = ConfigDatabase.Build(Path.Combine(root, "GameData"));
        var (cat, _) = PartCatalogue.FromDatabase(db);
        var withSwitch = cat.Parts.Where(p => p.B9Modules.Count > 0).ToList();
        var withDisable = cat.Parts.Where(p => B9PartSwitch.ReadDisabledTransforms(p.SourceNode).Count > 0).ToList();
        Console.WriteLine($"parts {cat.Parts.Count}; with ModuleB9PartSwitch {withSwitch.Count}; with ModuleB9DisableTransform {withDisable.Count} ({withDisable.Count(p => p.B9Modules.Count == 0)} of them with no switch); B9_TANK_TYPE nodes {cat.B9TankTypes.Count}");
        Console.WriteLine($"switch modules {withSwitch.Sum(p => p.B9Modules.Count)}; subtypes {withSwitch.Sum(p => p.B9Modules.Sum(m => m.Subtypes.Count))}; modules with switchInFlight {withSwitch.Sum(p => p.B9Modules.Count(m => m.SwitchInFlight))}");

        var keyCounts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var partsBefore = 0;
        var partsAfter = 0;
        var unhandled = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var part in withSwitch)
        {
            var allBefore = true;
            var allAfter = true;
            foreach (var module in part.SourceNode.Nodes.Where(n => n.Name == "MODULE" && n.GetValues("name").FirstOrDefault()?.Trim() == "ModuleB9PartSwitch"))
                foreach (var subtype in module.Nodes.Where(n => n.Name == "SUBTYPE"))
                    foreach (var key in subtype.Children.Select(Key).Distinct())
                    {
                        keyCounts[key] = keyCounts.GetValueOrDefault(key) + 1;
                        if (BeforeKeys.Contains(key) || MenuOnly.Contains(key))
                            continue;
                        allBefore = false;
                        if (AfterKeys.Contains(key))
                            continue;
                        allAfter = false;
                        unhandled[key] = unhandled.GetValueOrDefault(key) + 1;
                    }
            // ModuleB9DisableTransform was not read before.
            if (B9PartSwitch.ReadDisabledTransforms(part.SourceNode).Count > 0)
                allBefore = false;
            if (allBefore) partsBefore++;
            if (allAfter) partsAfter++;
        }
        Console.WriteLine("subtype keys and nodes (subtypes carrying each): " + string.Join(", ", keyCounts.Select(k => k.Key + " " + k.Value)));
        Console.WriteLine($"switch parts whose every subtype key was read before plan 1390: {partsBefore} of {withSwitch.Count}; after: {partsAfter} of {withSwitch.Count}");
        Console.WriteLine("subtype keys still not read (subtypes carrying each): " + (unhandled.Count == 0 ? "none" : string.Join(", ", unhandled.Select(k => k.Key + " " + k.Value))));

        // What each module patch (MODULE { IDENTIFIER, DATA }) does: the module it names, whether it matched, whether the bound part's module carries every DATA value.
        var patchesByModule = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int patches = 0, matched = 0, valuesOk = 0, partsWithPatch = 0, partsPatchesAllWork = 0;
        foreach (var part in withSwitch)
        {
            var any = false;
            var allWork = true;
            foreach (var module in part.B9Modules)
                foreach (var subtype in module.Subtypes)
                {
                    if (subtype.ModulePatches is not { Count: > 0 } list)
                        continue;
                    any = true;
                    var bound = part.WithB9Choices(new Dictionary<string, string> { [module.ModuleId] = subtype.Name });
                    foreach (var patch in list)
                    {
                        patches++;
                        var name = patch.Identifier.GetValues("name").FirstOrDefault()?.Trim() ?? "?";
                        patchesByModule[name] = patchesByModule.GetValueOrDefault(name) + 1;
                        var target = bound.SourceNode.Nodes.FirstOrDefault(m => m.Name == "MODULE" && Matches(m, patch.Identifier));
                        if (target is null) { allWork = false; continue; }
                        matched++;
                        var ok = patch.Data.Pairs.All(p => target.GetValues(p.Key).Contains(p.Value))
                            && patch.Data.Nodes.All(n => target.Nodes.Count(t => t.Name == n.Name) == patch.Data.Nodes.Count(d => d.Name == n.Name));
                        if (ok) valuesOk++; else allWork = false;
                    }
                }
            if (any) { partsWithPatch++; if (allWork) partsPatchesAllWork++; }
        }
        Console.WriteLine($"module patches (IDENTIFIER/DATA in a subtype): {patches} in {partsWithPatch} parts; the module is found {matched}; its values are the DATA's {valuesOk}; parts whose patches all work {partsPatchesAllWork}");
        Console.WriteLine("patched modules: " + string.Join(", ", patchesByModule.Select(k => k.Key + " " + k.Value)));
        Console.WriteLine("disabled transforms: " + string.Join(", ", withDisable.Select(p => p.Name + "=" + string.Join("|", B9PartSwitch.ReadDisabledTransforms(p.SourceNode)) + " hidden=" + string.Join("|", p.B9HiddenTransforms))));
        Console.WriteLine("subtype part fields set: " + withSwitch.Sum(p => p.B9Modules.Sum(m => m.Subtypes.Count(s => s.PartFields is not null))) + " subtypes");
        Console.WriteLine("subtypes with upgradeRequired: " + withSwitch.Sum(p => p.B9Modules.Sum(m => m.Subtypes.Count(s => s.UpgradeRequired is not null))));
    }

    static bool Matches(ConfigNode module, ConfigNode identifier) =>
        identifier.Pairs.All(p => module.GetValues(p.Key) is { Count: > 0 } v && v[0].Trim() == p.Value.Trim());
}
