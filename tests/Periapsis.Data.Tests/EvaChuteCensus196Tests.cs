// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>Plan 196 census: kerbalEVA* part configs, non-ModuleParachute chute modules, kerbalEVA drag cubes. Prints; asserts only that data loaded.</summary>
[Trait("Tier", "Install")]
public class EvaChuteCensus196Tests
{
    private readonly ITestOutputHelper _out;
    public EvaChuteCensus196Tests(ITestOutputHelper o) => _out = o;

    private static string ModName(ConfigNode n) => n.GetValues("name") is { Count: > 0 } v ? v[0] : "?";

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
        var save = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try { Run(); } finally { CultureInfo.CurrentCulture = save; }
    }

    private void Run()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var gameData = Path.Combine(root, "GameData");
        if (!Directory.Exists(gameData)) { _out.WriteLine("no GameData"); return; }

        var (catalogue, errors) = InstallCache.PartCatalogueFrom(gameData);
        var parts = catalogue.Parts;
        _out.WriteLine($"covered: every *.cfg under GameData (recursive); {parts.Count} parts, {errors.Count} cfg parse errors");

        var eva = parts.Where(p => p.Name.StartsWith("kerbalEVA", StringComparison.Ordinal))
            .OrderBy(p => p.Name, StringComparer.Ordinal).ToList();
        _out.WriteLine($"== (1) parts named kerbalEVA*: {eva.Count} of {parts.Count}");
        foreach (var p in eva)
        {
            _out.WriteLine($"--- {p.Name}  (title: {p.Title})  dir: {p.ConfigDirectory}  deprecated: {catalogue.IsDeprecated(p.Name)}");
            _out.WriteLine("  PART {");
            Dump("    ", p.SourceNode);
            _out.WriteLine("  }");
        }

        _out.WriteLine("== (2) modules with 'Chute' in the name on parts without a ModuleParachute module");
        int shown = 0, withMp = 0;
        foreach (var p in parts.OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            var mods = p.SourceNode.Nodes.Where(n => n.Name == "MODULE").ToList();
            if (mods.Any(m => ModName(m) == "ModuleParachute")) { withMp++; continue; }
            foreach (var m in mods.Where(m => ModName(m).Contains("Chute", StringComparison.OrdinalIgnoreCase)))
            {
                shown++;
                _out.WriteLine($"--- part {p.Name}  module {ModName(m)}");
                Dump("    ", m);
            }
        }
        _out.WriteLine($"(2) total: {shown} such modules; {withMp} parts carry ModuleParachute (excluded) of {parts.Count}");

        _out.WriteLine("== (3) PartDatabase.cfg kerbalEVA* entries");
        var cubesPath = Path.Combine(root, "PartDatabase.cfg");
        if (!File.Exists(cubesPath)) _out.WriteLine("no PartDatabase.cfg");
        else
        {
            var set = DragCubeSet.ParseFile(cubesPath);
            var hits = set.Parts.Where(c => c.Url.Split('/').Last().StartsWith("kerbalEVA", StringComparison.Ordinal)).ToList();
            _out.WriteLine($"entries: {hits.Count} of {set.Parts.Count}");
            foreach (var pc in hits)
            {
                _out.WriteLine($"--- url {pc.Url}  cubes: {pc.Cubes.Count}");
                foreach (var c in pc.Cubes)
                {
                    _out.WriteLine($"  cube '{c.Label}': centre ({c.Centre.X:R}, {c.Centre.Y:R}, {c.Centre.Z:R}) extent ({c.Extent.X:R}, {c.Extent.Y:R}, {c.Extent.Z:R})");
                    string[] names = { "XA", "XB", "YA", "YB", "ZA", "ZB" };
                    for (int i = 0; i < c.Faces.Count; i++)
                        _out.WriteLine($"    {names[i]}: area {c.Faces[i].Area:R} coeff {c.Faces[i].Coefficient:R} length {c.Faces[i].Length:R}");
                }
            }
        }
        Assert.True(parts.Count > 0);
    }
}
