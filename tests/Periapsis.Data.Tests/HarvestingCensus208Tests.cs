// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Periapsis.Data.Config;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>Plan 208 M1: census of drills, ore processors, animation groups, resource distribution nodes and Ore storage. Prints; asserts only that data loaded.</summary>
[Trait("Tier", "Install")]
public class HarvestingCensus208Tests
{
    private readonly ITestOutputHelper _out;
    public HarvestingCensus208Tests(ITestOutputHelper o) => _out = o;

    private static bool IsModule(ConfigNode n, string name) =>
        n.Name == "MODULE" && n.GetValues("name") is { Count: > 0 } v && v[0] == name;

    private void Dump(string indent, ConfigNode n)
    {
        foreach (var e in n.Children)
        {
            if (e is ConfigPair p) _out.WriteLine($"{indent}{p.Key} = {p.Value}");
            else if (e is ConfigNode c) { _out.WriteLine($"{indent}{c.Name} {{"); Dump(indent + "  ", c); _out.WriteLine($"{indent}}}"); }
        }
    }

    private static bool Mentions(ConfigNode n, string text) =>
        n.Pairs.Any(p => p.Value == text) || n.Nodes.Any(c => Mentions(c, text));

    private static void NodeNames(ConfigNode n, string path, SortedDictionary<string, int> into)
    {
        var p = path + "/" + n.Name;
        into[p] = into.GetValueOrDefault(p) + 1;
        foreach (var c in n.Nodes) NodeNames(c, p, into);
    }

    [InstallFact]
    public void Census()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var partsPath = Path.Combine(root, "GameData", "Squad", "Parts");
        var cubesPath = Path.Combine(root, "PartDatabase.cfg");
        var resPath = Path.Combine(root, "GameData", "Squad", "Resources");
        if (!Directory.Exists(partsPath) || !File.Exists(cubesPath)) { _out.WriteLine("no parts dir / PartDatabase"); return; }

        var (catalogue, _) = InstallCache.PartCatalogueFrom(partsPath);
        var cubes = DragCubeSet.ParseFile(cubesPath);
        var parts = catalogue.Parts;
        _out.WriteLine($"parts loaded: {parts.Count} (listed {catalogue.ListedParts.Count}; deprecated flagged {parts.Count(p => catalogue.IsDeprecated(p.Name))})");

        foreach (var mod in new[] { "ModuleResourceHarvester", "ModuleAnimationGroup", "ModuleResourceConverter" })
        {
            var hits = parts.Where(p => p.SourceNode.Nodes.Any(n => IsModule(n, mod))).OrderBy(p => p.Name, StringComparer.Ordinal).ToList();
            _out.WriteLine($"== parts with {mod}: {hits.Count} of {parts.Count}");
            var keyCounts = new SortedDictionary<string, int>(StringComparer.Ordinal);
            int multi = 0, modules = 0;
            foreach (var p in hits)
            {
                var mods = p.SourceNode.Nodes.Where(n => IsModule(n, mod)).ToList();
                modules += mods.Count;
                if (mods.Count > 1) multi++;
                _out.WriteLine($"--- {p.Name}  (title: {p.Title})  deprecated={catalogue.IsDeprecated(p.Name)}  {mod} modules: {mods.Count}");
                _out.WriteLine("  all module names on part: " + string.Join(", ", p.SourceNode.Nodes.Where(n => n.Name == "MODULE").Select(n => n.GetValues("name").FirstOrDefault())));
                _out.WriteLine("  RESOURCE nodes on part: " + string.Join(", ", p.SourceNode.Nodes.Where(n => n.Name == "RESOURCE").Select(n => $"{n.GetValues("name").FirstOrDefault()} amount={n.GetValues("amount").FirstOrDefault()} max={n.GetValues("maxAmount").FirstOrDefault()}")));
                int i = 0;
                foreach (var m in mods)
                {
                    _out.WriteLine($"  module[{i++}]");
                    Dump("    ", m);
                    foreach (var k in m.Pairs.Select(x => x.Key).Distinct()) keyCounts[k] = keyCounts.GetValueOrDefault(k) + 1;
                }
                if (mod == "ModuleAnimationGroup" || mod == "ModuleResourceHarvester")
                {
                    var pc = cubes.Parts.FirstOrDefault(c => c.Url.EndsWith("/" + p.Name, StringComparison.Ordinal));
                    if (pc == null) _out.WriteLine("  cubes: none in PartDatabase");
                    else foreach (var c in pc.Cubes)
                        _out.WriteLine($"  cube '{c.Label}': total face area {c.Faces.Sum(f => f.Area):F4}");
                }
                foreach (var extra in new[] { "ModuleCoreHeat", "ModuleOverheatDisplay", "ModuleCoreHeatNoCatchup" })
                    foreach (var m in p.SourceNode.Nodes.Where(n => IsModule(n, extra)))
                    { _out.WriteLine($"  [{extra}]"); Dump("    ", m); }
            }
            _out.WriteLine($"summary {mod}: parts {hits.Count} of {parts.Count}; modules {modules}; parts with >1 such module {multi}");
            _out.WriteLine("key presence (modules count): " + string.Join(", ", keyCounts.Select(x => $"{x.Key}={x.Value}")));
        }

        _out.WriteLine("== (3b) localisation strings (en-us) for the tags used by drill / converter / animation-group modules");
        var tags = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var p in parts)
            foreach (var m in p.SourceNode.Nodes.Where(n => IsModule(n, "ModuleResourceHarvester") || IsModule(n, "ModuleResourceConverter") || IsModule(n, "ModuleAnimationGroup")))
                foreach (var pair in m.Pairs.Where(x => x.Value.StartsWith("#autoLOC_", StringComparison.Ordinal))) tags.Add(pair.Value);
        foreach (var p in parts) foreach (var t in new[] { p.Title }) if (t != null && (p.Name is "MiniDrill" or "RadialDrill" or "ISRU" or "MiniISRU" or "LargeTank" or "SmallTank" or "RadialOreTank")) tags.Add(t);
        tags.Add("#autoLOC_501007"); tags.Add("#autoLOC_6002103");
        var locPath = Path.Combine(root, "GameData", "Squad", "Localization", "dictionary.cfg");
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        if (File.Exists(locPath))
        {
            var dict = Periapsis.Data.Localization.LocalizationDictionary.Load(File.ReadAllText(locPath));
            foreach (var t in tags) if (dict.TryLookup("en-us", t, out var val)) found[t] = val;
        }
        foreach (var t in tags) _out.WriteLine($"  {t} = {(found.TryGetValue(t, out var v) ? v : "(not found)")}");
        _out.WriteLine($"  tags {tags.Count}, resolved {found.Count}");

        _out.WriteLine("== (4) Resources folder");
        if (!Directory.Exists(resPath)) _out.WriteLine("no Resources dir");
        else
        {
            var files = Directory.GetFiles(resPath, "*.cfg", SearchOption.AllDirectories);
            _out.WriteLine($"cfg files: {files.Length}: " + string.Join(", ", files.Select(f => Path.GetRelativePath(resPath, f))));
            var names = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var oreNodes = new List<(string file, ConfigNode node)>();
            var oreDefs = new List<(string file, ConfigNode node)>();
            foreach (var f in files)
            {
                var r = ConfigParser.ParseFile(f);
                if (r.File == null) { _out.WriteLine($"parse fail {f}"); continue; }
                foreach (var n in r.File.Nodes)
                {
                    NodeNames(n, "", names);
                    if (n.Name == "RESOURCE_DEFINITION" && n.GetValues("name").FirstOrDefault() == "Ore") oreDefs.Add((f, n));
                    else if (n.Name != "RESOURCE_DEFINITION" && Mentions(n, "Ore")) oreNodes.Add((f, n));
                }
            }
            _out.WriteLine("node paths (count): " + string.Join("; ", names.Select(x => $"{x.Key}={x.Value}")));
            _out.WriteLine($"-- Ore resource definitions: {oreDefs.Count}");
            foreach (var (f, n) in oreDefs) { _out.WriteLine($"  [{Path.GetFileName(f)}]"); Dump("    ", n); }
            _out.WriteLine($"-- non-definition top-level nodes mentioning Ore: {oreNodes.Count}");
            foreach (var (f, n) in oreNodes)
            {
                _out.WriteLine($"  [{Path.GetFileName(f)}] {n.Name}");
                Dump("    ", n);
            }
        }

        _out.WriteLine("== (4b) other GameData cfg files with PLANETARY_RESOURCE / BIOME_RESOURCE / RESOURCE_DEFINITION");
        var gd = Path.Combine(root, "GameData");
        foreach (var f in Directory.GetFiles(gd, "*.cfg", SearchOption.AllDirectories))
        {
            if (f.StartsWith(resPath, StringComparison.OrdinalIgnoreCase)) continue;
            string text;
            try { text = File.ReadAllText(f); } catch { continue; }
            if (text.Contains("PLANETARY_RESOURCE") || text.Contains("BIOME_RESOURCE") || text.Contains("RESOURCE_DEFINITION"))
                _out.WriteLine("  " + Path.GetRelativePath(gd, f));
        }

        var oreParts = parts.Where(p => p.SourceNode.Nodes.Any(n => n.Name == "RESOURCE" && n.GetValues("name").FirstOrDefault() == "Ore")).OrderBy(p => p.Name, StringComparer.Ordinal).ToList();
        _out.WriteLine($"== (5) parts with RESOURCE Ore: {oreParts.Count} of {parts.Count}");
        foreach (var p in oreParts)
        {
            _out.WriteLine($"--- {p.Name} (title: {p.Title}) deprecated={catalogue.IsDeprecated(p.Name)}");
            foreach (var n in p.SourceNode.Nodes.Where(n => n.Name == "RESOURCE")) { _out.WriteLine("  RESOURCE {"); Dump("    ", n); _out.WriteLine("  }"); }
        }

        _out.WriteLine("== (6) stock craft saved keys");
        var craftFiles = new List<string>();
        foreach (var sub in new[] { "VAB", "SPH" })
        {
            var d = Path.Combine(root, "Ships", sub);
            if (Directory.Exists(d)) craftFiles.AddRange(Directory.GetFiles(d, "*.craft", SearchOption.AllDirectories));
        }
        var targets = new[] { "ModuleResourceHarvester", "ModuleAnimationGroup", "ModuleResourceConverter", "ModuleCoreHeat", "ModuleOverheatDisplay" };
        int parsed = 0, oreRes = 0, craftWithOre = 0;
        var saved = targets.ToDictionary(t => t, t => new SortedDictionary<string, SortedDictionary<string, int>>(StringComparer.Ordinal));
        var blocks = targets.ToDictionary(t => t, t => 0);
        var perPart = targets.ToDictionary(t => t, t => new SortedDictionary<string, int>(StringComparer.Ordinal));
        foreach (var f in craftFiles)
        {
            CraftDocument doc;
            try { doc = CraftDocument.Parse(File.ReadAllText(f)); } catch { continue; }
            parsed++;
            bool ore = false;
            foreach (var part in doc.Parts)
            {
                var pn = part.GetPartName();
                foreach (var t in targets)
                    foreach (var m in part.ChildNodes.Where(n => IsModule(n, t)))
                    {
                        blocks[t]++;
                        perPart[t][pn] = perPart[t].GetValueOrDefault(pn) + 1;
                        foreach (var pair in m.Pairs)
                        {
                            if (!saved[t].TryGetValue(pair.Key, out var vals)) saved[t][pair.Key] = vals = new(StringComparer.Ordinal);
                            vals[pair.Value] = vals.GetValueOrDefault(pair.Value) + 1;
                        }
                    }
                foreach (var r in part.ChildNodes.Where(n => n.Name == "RESOURCE" && n.GetValues("name").FirstOrDefault() == "Ore")) { oreRes++; ore = true; }
            }
            if (ore) craftWithOre++;
        }
        _out.WriteLine($"craft files parsed {parsed} of {craftFiles.Count}; craft with an Ore RESOURCE: {craftWithOre}; Ore RESOURCE blocks {oreRes}");
        foreach (var t in targets)
        {
            _out.WriteLine($"-- {t}: {blocks[t]} blocks; per part: " + string.Join(", ", perPart[t].Select(x => $"{x.Key}={x.Value}")));
            foreach (var kv in saved[t])
                _out.WriteLine($"   {kv.Key}: {kv.Value.Values.Sum()} occurrences, {kv.Value.Count} distinct: "
                    + string.Join(", ", kv.Value.OrderByDescending(x => x.Value).Take(12).Select(x => $"'{x.Key}'x{x.Value}")));
        }
        Assert.True(parts.Count > 0);
    }
}
