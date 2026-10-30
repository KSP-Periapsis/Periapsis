// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>Plan 370: every RCS part of the install gives a nozzle position for each nozzle direction (so no jet starts at the part origin).</summary>
[Trait("Tier", "Install")]
public class RcsNozzleSurvey370Tests
{
    private readonly ITestOutputHelper _out;
    public RcsNozzleSurvey370Tests(ITestOutputHelper o) => _out = o;

    [InstallFact]
    public void Every_stock_rcs_part_has_a_position_for_each_nozzle()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) return;
        var (catalogue, _) = InstallCache.PartCatalogueFrom(System.IO.Path.Combine(root, "GameData"));
        var rcs = RcsData.ResolveDirections(RcsData.BuildByPartName(catalogue.Parts), root);
        Assert.NotEmpty(rcs);
        foreach (var (name, e) in rcs)
        {
            _out.WriteLine($"{name}: {e.ResolvedDirections.Count} directions, positions {(e.Positions is null ? "NONE" : e.Positions.Count.ToString())}, scale {e.ModelScale}");
            Assert.True(e.ResolvedDirections.Count > 0, $"{name} has no directions");
            Assert.True(e.Positions is { } p && p.Count == e.ResolvedDirections.Count, $"{name}: nozzle positions do not line up with the directions");
        }
    }
}
