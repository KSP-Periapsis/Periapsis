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

/// <summary>Plan 209 M1: census of part variants (module, VARIANT nodes, cube labels, saved craft keys). Prints; asserts only that data loaded.</summary>
[Trait("Tier", "Install")]
public class PartVariantsCensus209Tests
{
    private readonly ITestOutputHelper _out;
    public PartVariantsCensus209Tests(ITestOutputHelper o) => _out = o;

    private const string Mod = "ModulePartVariants";
    private static bool IsModule(ConfigNode n, string name) =>
        n.Name == "MODULE" && n.GetValues("name") is { Count: > 0 } v && v[0].Trim() == name;

    private static string Hist(IEnumerable<string> xs) =>
        string.Join(", ", xs.GroupBy(x => x).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"'{g.Key}'x{g.Count()}"));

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
        var hits = parts.Where(p => p.SourceNode.Nodes.Any(n => IsModule(n, Mod))).OrderBy(p => p.Name, StringComparer.Ordinal).ToList();
        _out.WriteLine($"parts loaded {parts.Count}; with {Mod}: {hits.Count}; modules per part: {Hist(hits.Select(p => p.SourceNode.Nodes.Count(n => IsModule(n, Mod)).ToString()))}");
        _out.WriteLine($"deprecated among hits: {hits.Count(p => catalogue.IsDeprecated(p.Name))}");

        var moduleKeys = new List<string>(); var variantKeys = new List<string>(); var variantChildren = new List<string>();
        var goChildNodes = new List<string>(); var texKeys = new List<string>(); var nodesKeys = new List<string>();
        var extraKeys = new List<string>(); var vcount = new List<string>(); var massVals = new List<string>(); var costVals = new List<string>();
        var goValues = new List<string>(); var baseKinds = new List<string>(); var texNodeCount = 0; var goNodeCount = 0; var nodesNodeCount = 0;
        int labelsEq = 0, labelsPartial = 0, labelsNone = 0, noCubes = 0;
        int variantsTotal = 0, variantsWithMass = 0, variantsWithCost = 0, variantsWithGo = 0, variantsWithTex = 0, variantsWithNodes = 0;

        foreach (var p in hits)
        {
            var m = p.SourceNode.Nodes.First(n => IsModule(n, Mod));
            foreach (var k in m.Pairs.Select(x => x.Key).Distinct()) moduleKeys.Add(k);
            foreach (var c in m.Nodes.Select(x => x.Name).Distinct()) variantChildren.Add("module/" + c);
            var variants = m.Nodes.Where(n => n.Name == "VARIANT").ToList();
            vcount.Add(variants.Count.ToString());
            variantsTotal += variants.Count;
            var bv = m.GetValues("baseVariant").FirstOrDefault();
            var names = variants.Select(v => v.GetValues("name").FirstOrDefault() ?? "").ToList();
            baseKinds.Add(bv == null ? "absent" : names.Contains(bv) ? (names[0] == bv ? "present,=first" : "present,!=first") : "present,not a variant name");
            foreach (var v in variants)
            {
                foreach (var k in v.Pairs.Select(x => x.Key).Distinct()) variantKeys.Add(k);
                foreach (var c in v.Nodes.Select(x => x.Name).Distinct()) variantChildren.Add("VARIANT/" + c);
                var mass = v.GetValues("mass").FirstOrDefault(); var cost = v.GetValues("cost").FirstOrDefault();
                if (mass != null) { variantsWithMass++; massVals.Add(mass); }
                if (cost != null) { variantsWithCost++; costVals.Add(cost); }
                var gos = v.Nodes.Where(n => n.Name == "GAMEOBJECTS").ToList();
                if (gos.Count > 0) variantsWithGo++;
                goNodeCount += gos.Count;
                foreach (var g in gos)
                {
                    foreach (var pr in g.Pairs) goValues.Add(pr.Value);
                    foreach (var n in g.Nodes) goChildNodes.Add(n.Name);
                }
                var texs = v.Nodes.Where(n => n.Name == "TEXTURE").ToList();
                if (texs.Count > 0) variantsWithTex++;
                texNodeCount += texs.Count;
                foreach (var t in texs) foreach (var k in t.Pairs.Select(x => x.Key)) texKeys.Add(k);
                var nds = v.Nodes.Where(n => n.Name == "NODES").ToList();
                if (nds.Count > 0) variantsWithNodes++;
                nodesNodeCount += nds.Count;
                foreach (var t in nds) foreach (var k in t.Pairs.Select(x => x.Key)) nodesKeys.Add(k);
                foreach (var t in v.Nodes.Where(n => n.Name == "EXTRA_INFO")) foreach (var k in t.Pairs.Select(x => x.Key)) extraKeys.Add(k);
            }

            var pc = cubes.Parts.FirstOrDefault(c => c.Url.EndsWith("/" + p.Name, StringComparison.Ordinal));
            if (pc == null) { noCubes++; _out.WriteLine($"  [no cubes] {p.Name}"); continue; }
            var labels = pc.Cubes.Select(c => c.Label).ToList();
            var ns = new HashSet<string>(names, StringComparer.Ordinal);
            var ls = new HashSet<string>(labels, StringComparer.Ordinal);
            string kind;
            if (ns.SetEquals(ls)) { labelsEq++; kind = "labels==variant names"; }
            else if (ls.Overlaps(ns)) { labelsPartial++; kind = "partial overlap"; }
            else { labelsNone++; kind = "no overlap"; }
            _out.WriteLine($"  {p.Name,-28} variants[{string.Join(",", names)}] base={bv ?? "-"} cubes[{string.Join(",", labels)}] => {kind}");
        }

        _out.WriteLine($"== variant-count distribution: {Hist(vcount)}  (variants total {variantsTotal})");
        _out.WriteLine($"== baseVariant: {Hist(baseKinds)}");
        _out.WriteLine($"== module keys (parts): {Hist(moduleKeys)}");
        _out.WriteLine($"== module child nodes: {Hist(variantChildren.Where(x => x.StartsWith("module/")))}");
        _out.WriteLine($"== VARIANT keys (variants): {Hist(variantKeys)}");
        _out.WriteLine($"== VARIANT child nodes (variants having it): {Hist(variantChildren.Where(x => x.StartsWith("VARIANT/")))}");
        _out.WriteLine($"== cube labels vs variant names over {hits.Count - noCubes} parts with cubes ({noCubes} without): equal sets {labelsEq}; partial overlap {labelsPartial}; no overlap {labelsNone}");
        _out.WriteLine($"== variants with mass {variantsWithMass}/{variantsTotal}: {Hist(massVals)}");
        _out.WriteLine($"== variants with cost {variantsWithCost}/{variantsTotal}: {Hist(costVals)}");
        _out.WriteLine($"== GAMEOBJECTS nodes {goNodeCount} in {variantsWithGo} variants; child nodes: {Hist(goChildNodes)}; values: {Hist(goValues)}");
        _out.WriteLine($"== TEXTURE nodes {texNodeCount} in {variantsWithTex} variants; keys: {Hist(texKeys)}");
        _out.WriteLine($"== NODES nodes {nodesNodeCount} in {variantsWithNodes} variants; keys: {Hist(nodesKeys)}");
        _out.WriteLine($"== EXTRA_INFO keys: {Hist(extraKeys)}");


        _out.WriteLine("== numeric-label cube sets vs variant counts, and useMultipleDragCubes");
        int numericParts = 0, numericEqCount = 0;
        foreach (var p in hits)
        {
            var m = p.SourceNode.Nodes.First(n => IsModule(n, Mod));
            var nv = m.Nodes.Count(n => n.Name == "VARIANT");
            var pc = cubes.Parts.FirstOrDefault(c => c.Url.EndsWith("/" + p.Name, StringComparison.Ordinal));
            if (pc == null) continue;
            var num = pc.Cubes.Select(c => c.Label).Where(l => int.TryParse(l, out _)).ToList();
            var umdc = m.GetValues("useMultipleDragCubes").FirstOrDefault() ?? "absent";
            var perVariantUmdc = string.Join(",", m.Nodes.Where(n => n.Name == "VARIANT").Select(v => v.GetValues("useMultipleDragCubes").FirstOrDefault() ?? "-"));
            if (num.Count > 0) { numericParts++; if (num.Count == nv) numericEqCount++; }
            if (num.Count > 0 || pc.Cubes.Count > 1)
                _out.WriteLine($"   {p.Name,-28} variants {nv} numericLabels {num.Count} totalCubes {pc.Cubes.Count} useMultipleDragCubes(module)={umdc} (variants: {perVariantUmdc})");
        }
        _out.WriteLine($"   parts with numeric labels {numericParts}; of those numeric count == variant count {numericEqCount}");
        _out.WriteLine($"   useMultipleDragCubes (module): {Hist(hits.Select(p => p.SourceNode.Nodes.First(n => IsModule(n, Mod)).GetValues("useMultipleDragCubes").FirstOrDefault() ?? "absent"))}");
        _out.WriteLine($"   parts with exactly one cube labelled Default: {hits.Count(p => cubes.Parts.FirstOrDefault(c => c.Url.EndsWith("/" + p.Name, StringComparison.Ordinal)) is { } pc && pc.Cubes.Count == 1 && pc.Cubes[0].Label == "Default")}");
        foreach (var name in new[] { "liquidEngine3.v2", "fuelTank", "Mark1Cockpit", "solidBooster.v2" })
        {
            var p = parts.FirstOrDefault(x => x.Name == name);
            var m = p?.SourceNode.Nodes.FirstOrDefault(n => IsModule(n, Mod));
            if (m == null) continue;
            _out.WriteLine($"-- raw {name}"); Dump("   ", m);
        }
        var shownKinds = new HashSet<string>();
        foreach (var p in hits)
        {
            var m = p.SourceNode.Nodes.First(n => IsModule(n, Mod));
            foreach (var v in m.Nodes.Where(n => n.Name == "VARIANT"))
            {
                var sig = string.Join("|", v.Nodes.Select(n => n.Name).Distinct().OrderBy(x => x)) + "/" + string.Join(",", v.Pairs.Select(x => x.Key).Distinct().OrderBy(x => x));
                if (!shownKinds.Add(sig)) continue;
                _out.WriteLine($"-- variant shape example {p.Name}: {sig}"); Dump("   ", v);
            }
        }

        _out.WriteLine("== parts whose variants carry mass or cost");
        foreach (var p in hits)
        {
            var m = p.SourceNode.Nodes.First(n => IsModule(n, Mod));
            var vm = m.Nodes.Where(n => n.Name == "VARIANT").Select(v => $"{v.GetValues("name").FirstOrDefault()}:{v.GetValues("mass").FirstOrDefault() ?? "-"}/{v.GetValues("cost").FirstOrDefault() ?? "-"}").ToList();
            if (vm.Any(x => x.Split(':')[1] != "-/-"))
                _out.WriteLine($"   {p.Name} partMass={p.SourceNode.GetValues("mass").FirstOrDefault()} partCost={p.SourceNode.GetValues("cost").FirstOrDefault()} variants {string.Join(" ", vm)}");
        }

        var craftFiles = new List<string>();
        foreach (var sub in new[] { "VAB", "SPH" })
        {
            var d = Path.Combine(root, "Ships", sub);
            if (Directory.Exists(d)) craftFiles.AddRange(Directory.GetFiles(d, "*.craft", SearchOption.AllDirectories));
        }
        var hitNames = new HashSet<string>(hits.Select(h => h.Name), StringComparer.Ordinal);
        var savedKeys = new SortedDictionary<string, SortedDictionary<string, int>>(StringComparer.Ordinal);
        int parsed = 0, instances = 0, withBlock = 0, nonDefault = 0, defaultSaved = 0, noBlock = 0;
        var nonDefaultParts = new List<string>(); var variantishKeys = new List<string>();
        var craftsWithNonDefault = new HashSet<string>();
        var defaults = hits.ToDictionary(h => h.Name, h =>
        {
            var m = h.SourceNode.Nodes.First(n => IsModule(n, Mod));
            var first = m.Nodes.Where(n => n.Name == "VARIANT").Select(v => v.GetValues("name").FirstOrDefault()).FirstOrDefault();
            return m.GetValues("baseVariant").FirstOrDefault() ?? first;
        });
        string? rawShown = null;
        foreach (var f in craftFiles)
        {
            CraftDocument doc;
            try { doc = CraftDocument.Parse(File.ReadAllText(f)); } catch { continue; }
            parsed++;
            foreach (var part in doc.Parts)
            {
                var pn = part.GetPartName();
                if (!hitNames.Contains(pn)) continue;
                instances++;
                var blk = part.ChildNodes.Where(n => IsModule(n, Mod)).ToList();
                if (blk.Count == 0) noBlock++; else withBlock++;
                foreach (var b in blk)
                {
                    if (rawShown == null) { rawShown = f; _out.WriteLine($"-- raw craft block from {Path.GetFileName(f)} part {pn}"); Dump("   ", b); }
                    foreach (var pair in b.Pairs)
                    {
                        if (!savedKeys.TryGetValue(pair.Key, out var d)) savedKeys[pair.Key] = d = new(StringComparer.Ordinal);
                        d[pair.Value] = d.GetValueOrDefault(pair.Value) + 1;
                    }
                    var chosen = b.GetValues("selectedVariant").FirstOrDefault() ?? b.GetValues("moduleVariantName").FirstOrDefault();
                    if (chosen != null)
                    {
                        if (chosen == defaults[pn]) defaultSaved++;
                        else { nonDefault++; craftsWithNonDefault.Add(Path.GetFileName(f)); nonDefaultParts.Add(pn + "=" + chosen + " (default " + defaults[pn] + ")"); }
                    }
                }
                foreach (var mm in part.ChildNodes.Where(n => n.Name == "MODULE"))
                    foreach (var pr in mm.Pairs.Where(x => x.Key.Contains("ariant", StringComparison.OrdinalIgnoreCase)))
                        variantishKeys.Add($"{mm.GetValues("name").FirstOrDefault()}.{pr.Key}");
                foreach (var pr in part.Pairs.Where(x => x.Key.Contains("ariant", StringComparison.OrdinalIgnoreCase)))
                    variantishKeys.Add("PART." + pr.Key);
            }
        }
        _out.WriteLine($"== craft parsed {parsed} of {craftFiles.Count}; variant-part instances {instances}; with {Mod} block {withBlock}; without {noBlock}");
        _out.WriteLine($"== saved selection: equals default (baseVariant/first) {defaultSaved}; non-default {nonDefault} in {craftsWithNonDefault.Count} craft");
        _out.WriteLine($"== non-default parts: {Hist(nonDefaultParts)}");
        _out.WriteLine($"== variant-ish keys on variant parts (module.key): {Hist(variantishKeys)}");
        foreach (var kv in savedKeys)
            _out.WriteLine($"   saved key {kv.Key}: {kv.Value.Values.Sum()} occurrences: " + string.Join(", ", kv.Value.OrderByDescending(x => x.Value).Take(15).Select(x => $"'{x.Key}'x{x.Value}")));
        Assert.True(parts.Count > 0);
    }
}
