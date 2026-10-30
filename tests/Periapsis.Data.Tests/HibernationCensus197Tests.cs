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

/// <summary>Plan 197: census of ModuleCommand (hibernation) in the install's parts and stock craft. Prints; asserts only that data loaded.</summary>
[Trait("Tier", "Install")]
public class HibernationCensus197Tests
{
    private readonly ITestOutputHelper _out;
    public HibernationCensus197Tests(ITestOutputHelper o) => _out = o;

    private const string Mod = "ModuleCommand";

    private static bool IsModule(ConfigNode n, string name) =>
        n.Name == "MODULE" && n.GetValues("name") is { Count: > 0 } v && v[0] == name;

    private static string One(ConfigNode n, string key) =>
        n.GetValues(key) is { Count: > 0 } v ? string.Join("|", v) : "-";

    [InstallFact]
    public void Census()
    {
        var save = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try { Run(); } finally { CultureInfo.CurrentCulture = save; }
    }

    private static void Bump(SortedDictionary<string, int> d, string k) => d[k] = d.GetValueOrDefault(k) + 1;

    private void Run()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var gameData = Path.Combine(root, "GameData");
        if (!Directory.Exists(gameData)) { _out.WriteLine("no GameData"); return; }

        var (catalogue, errors) = InstallCache.PartCatalogueFrom(gameData);
        var parts = catalogue.Parts;
        _out.WriteLine($"covered: every *.cfg under GameData (recursive); {parts.Count} parts, {errors.Count} cfg parse errors");

        var hits = parts.Where(p => p.SourceNode.Nodes.Any(n => IsModule(n, Mod)))
            .OrderBy(p => p.Name, StringComparer.Ordinal).ToList();
        _out.WriteLine($"== parts with {Mod}: {hits.Count} of {parts.Count}");
        var hib = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var mult = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int hibTrueNoMult = 0;
        foreach (var p in hits)
        {
            var mods = p.SourceNode.Nodes.Where(n => IsModule(n, Mod)).ToList();
            foreach (var m in mods)
            {
                var ec = m.Nodes.Where(n => n.Name == "RESOURCE" && One(n, "name") == "ElectricCharge").Select(n => One(n, "rate")).ToList();
                var h = One(m, "hasHibernation");
                var hm = One(m, "hibernationMultiplier");
                Bump(hib, h); Bump(mult, hm);
                if (h.Equals("true", StringComparison.OrdinalIgnoreCase) && hm == "-") hibTrueNoMult++;
                var others = new List<string>();
                foreach (var e in m.Children)
                {
                    if (e is ConfigPair pr)
                    {
                        if (pr.Key is "name" or "minimumCrew" or "hasHibernation" or "hibernationMultiplier") continue;
                        others.Add($"{pr.Key}={pr.Value}");
                    }
                    else if (e is ConfigNode c && c.Name != "RESOURCE") others.Add($"[node {c.Name}]");
                    else if (e is ConfigNode r) others.Add($"[RESOURCE name={One(r, "name")} rate={One(r, "rate")}]");
                }
                _out.WriteLine($"{p.Name} | minimumCrew={One(m, "minimumCrew")} | EC rate={(ec.Count == 0 ? "-" : string.Join(",", ec))} | hasHibernation={h} | hibernationMultiplier={hm} | modules={mods.Count} | others: {string.Join("; ", others)}");
            }
        }
        _out.WriteLine("== summary hasHibernation: " + string.Join(", ", hib.Select(x => $"'{x.Key}'x{x.Value}")));
        _out.WriteLine("== summary hibernationMultiplier: " + string.Join(", ", mult.Select(x => $"'{x.Key}'x{x.Value}")));
        _out.WriteLine($"== hasHibernation=true without multiplier: {hibTrueNoMult}");

        _out.WriteLine($"== stock craft {Mod} saved keys");
        var craftFiles = new List<string>();
        foreach (var sub in new[] { "VAB", "SPH" })
        {
            var d = Path.Combine(root, "Ships", sub);
            if (Directory.Exists(d)) craftFiles.AddRange(Directory.GetFiles(d, "*.craft", SearchOption.AllDirectories));
        }
        int parsed = 0, craftWith = 0, blocks = 0;
        var saved = new SortedDictionary<string, SortedDictionary<string, int>>(StringComparer.Ordinal);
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
                    foreach (var pair in m.Pairs)
                    {
                        if (!saved.TryGetValue(pair.Key, out var vals)) saved[pair.Key] = vals = new(StringComparer.Ordinal);
                        Bump(vals, pair.Value);
                    }
                }
            if (any) craftWith++;
        }
        _out.WriteLine($"craft files: {parsed} parsed of {craftFiles.Count}; {craftWith} contain {Mod}; {blocks} blocks");
        foreach (var kv in saved)
            _out.WriteLine($"  {kv.Key}: {kv.Value.Values.Sum()} occurrences, {kv.Value.Count} distinct: "
                + string.Join(", ", kv.Value.OrderByDescending(x => x.Value).Take(15).Select(x => $"'{x.Key}'x{x.Value}")));
        Assert.True(parts.Count > 0);
    }
}
