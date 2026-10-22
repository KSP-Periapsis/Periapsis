// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 518: a bell whose thrust transform sits at its own lip (the Poodle-class engine's single bell) is measured, not given the thrust-based radius.</summary>
public class Plume518Tests
{
    private readonly Xunit.Abstractions.ITestOutputHelper _out;
    public Plume518Tests(Xunit.Abstractions.ITestOutputHelper o) => _out = o;

    [Fact]
    public void A_bell_ending_at_the_thrust_transform_is_measured_at_its_lip()
    {
        // (metres below the transform, metres from the axis): a flaring bell whose lowest vertices are 2 cm above the transform, plus a wide shroud outside the reach.
        var bell = new List<(double, double)>
        {
            (-0.02, 0.50), (-0.08, 0.50), (-0.25, 0.47), (-0.35, 0.46), (-0.6, 0.38), (-1.0, 0.25), (-0.1, 1.4),
        };
        Assert.True(ExhaustRules.TryMeasureBellExit(bell, 0.335, out var offset, out var radius));
        Assert.True(System.Math.Abs(radius - 0.5) < 1e-9, "radius " + radius);
        Assert.True(System.Math.Abs(offset) < 1e-9);
    }

    [Fact]
    public void A_cylinder_ending_at_the_transform_is_not_a_bell()
    {
        var body = new List<(double, double)> { (-0.02, 0.28), (-0.1, 0.28), (-0.3, 0.28), (-0.5, 0.28) };
        Assert.False(ExhaustRules.TryMeasureBellExit(body, 0.09, out _, out _));
    }

    [Fact]
    public void Corpus_engines_with_variants_are_listed()
    {
        var install = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (install is null)
            return;
        var catalogue = PartCatalogue.FromDirectory(Path.Combine(install, "GameData")).Item1;
        var engines = catalogue.Parts.Where(p => ExhaustRules.HasEngineModule(p) && PartVariantsData.ReadPart(p) is not null).ToList();
        foreach (var part in engines)
            _out.WriteLine(part.Name + ": " + string.Join(", ", PartVariantsData.ReadPart(part)!.Options.Select(o => o.Name + (o.GameObjects.Count > 0 ? "(objects)" : ""))));
        _out.WriteLine(engines.Count + " engines with variants (the harness `plumes` census measures each variant's bell)");
        Assert.Contains(engines, p => p.Name == "liquidEngine2-2_v2");
    }
}
