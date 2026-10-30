// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.IO;
using System.Linq;
using Periapsis.Data.Parts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>Plan 196 M1/M2: the person-outside chute keys and the <c>evaChute</c> cube set, read from the whole install.</summary>
[Trait("Tier", "Install")]
public class EvaChuteDataTests
{
    private readonly ITestOutputHelper _out;
    public EvaChuteDataTests(ITestOutputHelper o) => _out = o;

    [InstallFact]
    public void Spec_is_read_from_the_full_variants_and_the_canopy_cubes_carry_the_chute_labels()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var (catalogue, _) = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData"));

        Assert.True(EvaChuteSpec.TryRead(catalogue.Parts, out var spec));
        _out.WriteLine($"read from {spec.SourcePartName}: {spec}");
        Assert.StartsWith(EvaChuteSpec.EvaPartPrefix, spec.SourcePartName);
        // The census values (identical on all four full variants).
        Assert.Equal(0.04, spec.MinAirPressureToOpen, 9);
        Assert.Equal(1000.0, spec.DeployAltitude, 9);
        Assert.Equal(1.0, spec.DeploymentSpeed, 9);
        Assert.Equal(1.0, spec.SemiDeploymentSpeed, 9);
        Assert.Equal(0.5, spec.AutoCutSpeed, 9);
        Assert.Equal(650.0, spec.CanopyMaxTempKelvin, 9);

        // Every full variant carries the same module (denominator: the variants that carry it).
        var carriers = catalogue.Parts.Where(p => p.Name.StartsWith(EvaChuteSpec.EvaPartPrefix, System.StringComparison.Ordinal)
            && p.SourceNode.Nodes.Any(n => n.Name == "MODULE" && n.GetValues("name") is { Count: > 0 } v && v[0] == EvaChuteSpec.ModuleName)).ToList();
        _out.WriteLine($"{carriers.Count} kerbalEVA* parts carry {EvaChuteSpec.ModuleName}");
        Assert.True(carriers.Count >= 1);

        var set = DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg"));
        var chute = set.Parts.Single(c => c.Url.Split('/').Last() == EvaChuteSpec.CanopyPartName);
        foreach (var c in chute.Cubes)
            _out.WriteLine($"evaChute cube '{c.Label}': " + string.Join(", ", c.Faces.Select(f => $"{f.Area.ToString("R", CultureInfo.InvariantCulture)}x{f.Coefficient.ToString("R", CultureInfo.InvariantCulture)}")));
        Assert.Equal(new[] { "Default" }, chute.Cubes.Select(c => c.Label).ToArray());

        // The cargo item's own cube is the packed pack, not a canopy. Which ModuleParachute parts carry the same drag triple?
        var matches = catalogue.Parts.Where(p => p.SourceNode.Nodes.Any(n => n.Name == "MODULE" && n.GetValues("name") is { Count: > 0 } v && v[0] == "ModuleParachute"
            && Eq(n, "stowedDrag", spec.StowedDrag) && Eq(n, "semiDeployedDrag", spec.SemiDeployedDrag) && Eq(n, "fullyDeployedDrag", spec.FullyDeployedDrag))).ToList();
        _out.WriteLine("ModuleParachute parts with the same drag triple: " + string.Join(", ", matches.Select(m => m.Name)));
        foreach (var m in matches)
        {
            var pc = set.Parts.SingleOrDefault(c => c.Url.Split('/').Last() == m.JoinKey);
            _out.WriteLine($"  {m.Name}: cubes " + (pc == null ? "none" : string.Join(",", pc.Cubes.Select(c => c.Label)))
                + (pc == null ? "" : "; DEPLOYED face area x raw coeff: " + string.Join(" ", pc.Cubes.Single(c => c.Label == "DEPLOYED").Faces.Select(f => $"{f.Area:R}x{f.Coefficient:R}"))));
        }
        Assert.True(matches.Count >= 1);
    }

    private static bool Eq(Periapsis.Data.Config.ConfigNode n, string key, double expected)
        => n.GetValues(key) is { Count: > 0 } v
           && double.TryParse(v[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && System.Math.Abs(d - expected) < 1e-9;
}
