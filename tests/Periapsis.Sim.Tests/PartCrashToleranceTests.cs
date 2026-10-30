// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 062 Block 1: crash tolerance reader tests.
/// </summary>
[Trait("Tier", "Install")]
public class PartCrashToleranceTests
{
    private readonly ITestOutputHelper _out;

    public PartCrashToleranceTests(ITestOutputHelper output) => _out = output;

    [InstallFact]
    public void Reads_crashTolerance_from_part_node()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = testPod
                mass = 0.8
                crashTolerance = 14
            }
            """);

        var tolerance = PartCrashTolerance.Read(def);
        Assert.Equal(14.0, tolerance);
    }

    [InstallFact]
    public void Missing_key_returns_fallback()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = testPod
                mass = 0.8
            }
            """);

        var tolerance = PartCrashTolerance.Read(def);
        Assert.Equal(PartCrashTolerance.FallbackMetresPerSecond, tolerance);
    }

    [InstallFact]
    public void Unparseable_key_returns_fallback()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = testPod
                mass = 0.8
                crashTolerance = abc
            }
            """);

        var tolerance = PartCrashTolerance.Read(def);
        Assert.Equal(PartCrashTolerance.FallbackMetresPerSecond, tolerance);
    }

    [InstallFact]
    public void Null_definition_returns_fallback()
    {
        var tolerance = PartCrashTolerance.Read(null!);
        Assert.Equal(PartCrashTolerance.FallbackMetresPerSecond, tolerance);
    }

    [InstallFact]
    public void Catalogue_denominator_reports_fallback_count()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }

        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = InstallCache.PartCatalogueFrom(Path.Combine(gameData, "Squad", "Parts"));

        var total = catalogue.Parts.Count;
        var fallbackCount = 0;
        foreach (var part in catalogue.Parts)
        {
            if (System.Math.Abs(PartCrashTolerance.Read(part) - PartCrashTolerance.FallbackMetresPerSecond) < 1e-9)
                fallbackCount++;
        }

        _out.WriteLine($"crashTolerance fallback: {fallbackCount} of {total}");
        // The corpus has ~114 parts with the key out of ~121 PART files. The 7 without are
        // flags and EVA prefabs that no editor craft contains, so the denominator should be
        // small relative to the total.
        Assert.True(total > 0, "catalogue should not be empty");
    }
}
