// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Craft;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 526: the fairing bases share one mesh and differ by the MODEL block's scale line; the drawn base must be as wide as its shell's first ring (baseRadius), and a picked-up base loses its shell.</summary>
[Trait("Tier", "Install")]
public class FairingBaseSize526Tests
{
    private readonly ITestOutputHelper _out;
    public FairingBaseSize526Tests(ITestOutputHelper o) => _out = o;

    private static string? Install => Periapsis.Data.Tests.KspCorpus.InstallRoot;

    [InstallFact]
    public void Block_scale_line_is_read_per_axis()
    {
        if (Install is null) { _out.WriteLine("no install"); return; }
        var catalogue = InstallCache.PartCatalogueFrom(Path.Combine(Install, "GameData")).Item1;
        var s = PartModelBlockScale.Read(catalogue.ByName["fairingSize1p5"]);
        Assert.Equal(1.5, s.X, 9);
        Assert.Equal(1.0, s.Y, 9);
        Assert.Equal(1.5, s.Z, 9);
        // The other bases carry their scale on the truss model, not the one named for the part: their mesh is already their size.
        Assert.Equal(1.0, PartModelBlockScale.Read(catalogue.ByName["fairingSize2"]).X, 9);
    }

    [InstallFact]
    public void Corpus_every_base_is_drawn_as_wide_as_its_base_radius()
    {
        if (Install is null) { _out.WriteLine("no install"); return; }
        var gameData = Path.Combine(Install, "GameData");
        var catalogue = InstallCache.PartCatalogueFrom(gameData).Item1;
        foreach (var name in new[] { "fairingSize1", "fairingSize1p5", "fairingSize2", "fairingSize3", "fairingSize4" })
        {
            var def = catalogue.ByName[name];
            var spec = FairingBuildSpec.Read(def)!;
            var model = MuMeshExtractor.ExtractFile(PartModelPathResolver.Resolve(def, gameData)!.Value.Path);
            var rs = model.RootScale is { Length: >= 3 } r ? r : new[] { 1f, 1f, 1f };
            var (bx, _, bz) = PartModelBlockScale.Read(def);
            var widest = 0.0;
            foreach (var mesh in model.Meshes)
            {
                if (mesh.IsCollision)
                    continue;
                for (var i = 0; i < mesh.Positions.Length; i += 3)
                {
                    var x = mesh.Positions[i] * rs[0] * def.ModelScale * bx;
                    var z = mesh.Positions[i + 2] * rs[2] * def.ModelScale * bz;
                    widest = System.Math.Max(widest, System.Math.Sqrt(x * x + z * z));
                }
            }
            _out.WriteLine($"{name}: baseRadius {spec.BaseRadius}, drawn widest {widest:F4}");
            Assert.InRange(widest, spec.BaseRadius * 0.95, spec.BaseRadius * 1.2); // a rim stands a little proud of the ring (5 to 14 %); the failure this guards was 1.5x
        }
    }

    [InstallFact]
    public void Picking_up_a_base_clears_its_built_shell()
    {
        var draft = new EditorAssemblyDraft();
        var shell = new FairingShell(new[] { new FairingSection(0, 1), new FairingSection(1, 0.5) }, 2, 100);
        var id = draft.PlaceRoot("fairingSize2");
        draft.SetLaunchSettings(id, new PartLaunchSettings { Fairing = shell });
        var taken = draft.DetachBranchBreakingSymmetry(id);
        Assert.Single(taken);
        Assert.Null(taken[0].LaunchSettings?.Fairing);
    }

    [InstallFact]
    public void Nose_runs_from_the_last_ring_to_the_axis_tangent_to_the_shell_and_square_to_the_axis()
    {
        var prev = new FairingSection(1.0, 1.25);
        var last = new FairingSection(2.0, 1.0);
        var rings = FairingNose.Rings(prev, last);
        Assert.Equal(FairingNose.Steps, rings.Count);
        Assert.Equal(0.0, rings[^1].Radius, 9);
        Assert.Equal(last.Height + last.Radius * FairingNose.HeightFactor, rings[^1].Height, 9);
        for (var i = 0; i < rings.Count; i++)
        {
            var before = i == 0 ? last : rings[i - 1];
            Assert.True(rings[i].Height > before.Height);
            Assert.True(rings[i].Radius < before.Radius);
        }
        // First step leaves along the shell's direction (slope dr/dh of the last segment, -0.25).
        var slope = (rings[0].Radius - last.Radius) / (rings[0].Height - last.Height);
        Assert.InRange(slope, -0.45, -0.1);
        // Last step arrives nearly square to the axis: much more radius lost than height gained.
        var end = rings[^1];
        var near = rings[^2];
        Assert.True((near.Radius - end.Radius) > 3 * (end.Height - near.Height));
        Assert.Empty(FairingNose.Rings(prev, new FairingSection(3.0, 0.0)));
    }
}
