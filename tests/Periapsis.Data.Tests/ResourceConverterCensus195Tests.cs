// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Periapsis.Data.Config;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>Plan 195 M1: census of ModuleResourceConverter in the install's parts and stock craft. Prints; asserts only that data loaded.</summary>
[Trait("Tier", "Install")]
public class ResourceConverterCensus195Tests
{
    private readonly ITestOutputHelper _out;
    public ResourceConverterCensus195Tests(ITestOutputHelper o) => _out = o;

    private const string Mod = "ModuleResourceConverter";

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
        var saveCulture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try { Run(); } finally { CultureInfo.CurrentCulture = saveCulture; }
    }

    private void Run()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var gameData = Path.Combine(root, "GameData");
        if (!Directory.Exists(gameData)) { _out.WriteLine("no GameData"); return; }

        var (catalogue, errors) = InstallCache.PartCatalogueFrom(gameData);
        var parts = catalogue.Parts;
        _out.WriteLine($"covered: every *.cfg under GameData (recursive, incl. zDeprecated); {parts.Count} parts, {errors.Count} cfg parse errors");
        foreach (var top in Directory.GetDirectories(gameData)) _out.WriteLine($"  top folder: {Path.GetFileName(top)}");

        var hits = parts.Where(p => p.SourceNode.Nodes.Any(n => IsModule(n, Mod)))
            .OrderBy(p => p.Name, StringComparer.Ordinal).ToList();
        _out.WriteLine($"== parts with {Mod}: {hits.Count} of {parts.Count}");
        foreach (var p in hits)
        {
            var mods = p.SourceNode.Nodes.Where(n => IsModule(n, Mod)).ToList();
            _out.WriteLine($"--- {p.Name}  (title: {p.Title})  dir: {p.ConfigDirectory}  {Mod} modules: {mods.Count}  deprecated: {catalogue.IsDeprecated(p.Name)}");
            int i = 0;
            foreach (var m in mods) { _out.WriteLine($"  module[{i++}] {{"); Dump("    ", m); _out.WriteLine("  }"); }
            // other modules, names only, for context
            _out.WriteLine("  all modules on part: " + string.Join(", ",
                p.SourceNode.Nodes.Where(n => n.Name == "MODULE").Select(n => n.GetValues("name") is { Count: > 0 } v ? v[0] : "?")));
        }

        _out.WriteLine("== stock craft ModuleResourceConverter saved keys");
        var craftFiles = new List<string>();
        foreach (var sub in new[] { "VAB", "SPH" })
        {
            var d = Path.Combine(root, "Ships", sub);
            if (Directory.Exists(d)) craftFiles.AddRange(Directory.GetFiles(d, "*.craft", SearchOption.AllDirectories));
        }
        int parsed = 0, craftWith = 0, blocks = 0;
        var saved = new SortedDictionary<string, SortedDictionary<string, int>>(StringComparer.Ordinal);
        var perPart = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var childNodes = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var f in craftFiles)
        {
            CraftDocument doc;
            try { doc = CraftDocument.Parse(File.ReadAllText(f)); } catch { continue; }
            parsed++;
            bool any = false;
            foreach (var part in doc.Parts)
                foreach (var m in part.ChildNodes.Where(n => IsModule(n, Mod)))
                {
                    blocks++; any = true;
                    var pn = part.GetPartName();
                    perPart[pn] = perPart.GetValueOrDefault(pn) + 1;
                    foreach (var c in m.Nodes) childNodes[c.Name] = childNodes.GetValueOrDefault(c.Name) + 1;
                    foreach (var pair in m.Pairs)
                    {
                        if (!saved.TryGetValue(pair.Key, out var vals)) saved[pair.Key] = vals = new(StringComparer.Ordinal);
                        vals[pair.Value] = vals.GetValueOrDefault(pair.Value) + 1;
                    }
                }
            if (any) craftWith++;
        }
        _out.WriteLine($"craft files: {parsed} parsed of {craftFiles.Count}; {craftWith} contain {Mod}; {blocks} blocks");
        foreach (var kv in saved)
            _out.WriteLine($"  {kv.Key}: {kv.Value.Values.Sum()} occurrences, {kv.Value.Count} distinct values: "
                + string.Join(", ", kv.Value.OrderByDescending(x => x.Value).Take(15).Select(x => $"'{x.Key}'x{x.Value}")));
        _out.WriteLine("  nested nodes in saved blocks: " + (childNodes.Count == 0 ? "none" : string.Join(", ", childNodes.Select(x => $"{x.Key}x{x.Value}"))));
        _out.WriteLine("  blocks per part: " + string.Join(", ", perPart.Select(x => $"{x.Key}={x.Value}")));
        Assert.True(parts.Count > 0);
    }
}
