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

/// <summary>Plan 193 M1: census of ModuleAnimateGeneric in the install's parts and stock craft. Prints; asserts only that data loaded.</summary>
[Trait("Tier", "Install")]
public class AnimateGenericCensus193Tests
{
    private readonly ITestOutputHelper _out;
    public AnimateGenericCensus193Tests(ITestOutputHelper o) => _out = o;

    private const string Mag = "ModuleAnimateGeneric";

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

    [InstallFact]
    public void Census()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var partsPath = Path.Combine(root, "GameData", "Squad", "Parts");
        var cubesPath = Path.Combine(root, "PartDatabase.cfg");
        if (!Directory.Exists(partsPath) || !File.Exists(cubesPath)) { _out.WriteLine("no parts dir / PartDatabase"); return; }

        var (catalogue, _) = InstallCache.PartCatalogueFrom(partsPath);
        var cubes = DragCubeSet.ParseFile(cubesPath);
        var parts = catalogue.Parts;
        var hits = parts.Where(p => p.SourceNode.Nodes.Any(n => IsModule(n, Mag)))
            .OrderBy(p => p.Name, StringComparer.Ordinal).ToList();
        _out.WriteLine($"== (1)-(3) parts with {Mag}: {hits.Count} of {parts.Count}");
        int multi = 0, withBay = 0, withCubes = 0, withAB = 0;
        var keyCounts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var p in hits)
        {
            var mods = p.SourceNode.Nodes.Where(n => IsModule(n, Mag)).ToList();
            if (mods.Count > 1) multi++;
            _out.WriteLine($"--- {p.Name}  (title: {p.Title})  {Mag} modules: {mods.Count}");
            int i = 0;
            foreach (var m in mods)
            {
                _out.WriteLine($"  module[{i++}]");
                Dump("    ", m);
                foreach (var k in m.Pairs.Select(x => x.Key).Distinct()) keyCounts[k] = keyCounts.GetValueOrDefault(k) + 1;
            }
            var bays = p.SourceNode.Nodes.Where(n => IsModule(n, "ModuleCargoBay")).ToList();
            if (bays.Count > 0) withBay++;
            _out.WriteLine($"  ModuleCargoBay: {(bays.Count == 0 ? "no" : bays.Count + " module(s)")}");
            foreach (var b in bays) Dump("    ", b);

            var pc = cubes.Parts.FirstOrDefault(c => c.Url.EndsWith("/" + p.Name, StringComparison.Ordinal));
            if (pc == null) { _out.WriteLine("  cubes: none in PartDatabase"); continue; }
            withCubes++;
            var labels = pc.Cubes.Select(c => c.Label).ToList();
            if (labels.Contains("A") && labels.Contains("B")) withAB++;
            foreach (var c in pc.Cubes)
                _out.WriteLine($"  cube '{c.Label}': total face area {c.Faces.Sum(f => f.Area):F4}  (XA {c.XA.Area:F3} XB {c.XB.Area:F3} YA {c.YA.Area:F3} YB {c.YB.Area:F3} ZA {c.ZA.Area:F3} ZB {c.ZB.Area:F3})");
        }

        _out.WriteLine("== (4) stock craft ModuleAnimateGeneric saved keys");
        var craftFiles = new List<string>();
        foreach (var sub in new[] { "VAB", "SPH" })
        {
            var d = Path.Combine(root, "Ships", sub);
            if (Directory.Exists(d)) craftFiles.AddRange(Directory.GetFiles(d, "*.craft", SearchOption.AllDirectories));
        }
        int parsed = 0, craftWith = 0, blocks = 0;
        var saved = new SortedDictionary<string, SortedDictionary<string, int>>(StringComparer.Ordinal);
        var perPart = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var f in craftFiles)
        {
            CraftDocument doc;
            try { doc = CraftDocument.Parse(File.ReadAllText(f)); } catch { continue; }
            parsed++;
            bool any = false;
            foreach (var part in doc.Parts)
                foreach (var m in part.ChildNodes.Where(n => IsModule(n, Mag)))
                {
                    blocks++; any = true;
                    var pn = part.GetPartName();
                    perPart[pn] = perPart.GetValueOrDefault(pn) + 1;
                    foreach (var pair in m.Pairs)
                    {
                        if (!saved.TryGetValue(pair.Key, out var vals)) saved[pair.Key] = vals = new(StringComparer.Ordinal);
                        vals[pair.Value] = vals.GetValueOrDefault(pair.Value) + 1;
                    }
                }
            if (any) craftWith++;
        }
        _out.WriteLine($"craft files: {parsed} parsed of {craftFiles.Count}; {craftWith} contain {Mag}; {blocks} blocks");
        foreach (var kv in saved)
            _out.WriteLine($"  {kv.Key}: {kv.Value.Values.Sum()} occurrences, {kv.Value.Count} distinct values: "
                + string.Join(", ", kv.Value.OrderByDescending(x => x.Value).Take(15).Select(x => $"'{x.Key}'x{x.Value}")));
        _out.WriteLine("  blocks per part: " + string.Join(", ", perPart.Select(x => $"{x.Key}={x.Value}")));

        _out.WriteLine("== summary");
        _out.WriteLine($"parts with {Mag}: {hits.Count} of {parts.Count}; with >1 such module: {multi} of {hits.Count}");
        _out.WriteLine($"with ModuleCargoBay: {withBay} of {hits.Count}; with PartDatabase cubes: {withCubes} of {hits.Count}; with A and B cubes: {withAB} of {hits.Count}");
        _out.WriteLine("module key presence (parts having key in >=1 module): " + string.Join(", ", keyCounts.Select(x => $"{x.Key}={x.Value}/{hits.Count}")));
        Assert.True(hits.Count > 0);
    }
}
