using Periapsis.Data.Parts;
using Xunit;

namespace Periapsis.Data.Tests;

/// <summary>Tests for plan 029: RCS transform name and model path parsing.</summary>
public class RcsDataTests
{
    [Fact]
    public void ThrusterTransformName_is_parsed_from_module()
    {
        var part = PartDefinition.Parse(@"
PART
{
    name = testRcs
    model = Squad/Parts/Utility/rcsBlockRV-105/model
    mass = 0.05
    MODULE
    {
        name = ModuleRCSFX
        thrusterPower = 1
        resourceName = MonoPropellant
        thrusterTransformName = thrusterTransform
        atmosphereCurve
        {
            key = 0 240
        }
    }
}");
        var map = RcsData.BuildByPartName(new[] { part });
        var entry = Assert.Single(map.Values);

        Assert.Equal("thrusterTransform", entry.ThrusterTransformName);
        Assert.Equal("Squad/Parts/Utility/rcsBlockRV-105/model", entry.ModelPath);
    }

    [Fact]
    public void Missing_thrusterTransformName_is_null()
    {
        var part = PartDefinition.Parse(@"
PART
{
    name = testRcs
    mass = 0.05
    MODULE
    {
        name = ModuleRCSFX
        thrusterPower = 1
        resourceName = MonoPropellant
        atmosphereCurve
        {
            key = 0 240
        }
    }
}");
        var map = RcsData.BuildByPartName(new[] { part });
        var entry = Assert.Single(map.Values);

        Assert.Null(entry.ThrusterTransformName);
        Assert.Null(entry.ModelPath);
    }

    [Fact]
    public void ResolveDirections_with_missing_model_returns_empty_directions()
    {
        var part = PartDefinition.Parse(@"
PART
{
    name = testRcs
    model = NonExistent/Path/model
    mass = 0.05
    MODULE
    {
        name = ModuleRCSFX
        thrusterPower = 1
        resourceName = MonoPropellant
        thrusterTransformName = someTransform
        atmosphereCurve
        {
            key = 0 240
        }
    }
}");
        var map = RcsData.BuildByPartName(new[] { part });

        // ResolveDirections should not throw even when the model doesn't exist.
        var resolved = RcsData.ResolveDirections(map, @"C:\nonexistent\install\root");
        var entry = Assert.Single(resolved.Values);

        // Directions should be empty (graceful fallback).
        Assert.Empty(entry.ResolvedDirections);
    }

    [Fact]
    public void ResolvedDirections_returns_empty_list_when_directions_null()
    {
        var part = PartDefinition.Parse(@"
PART
{
    name = testRcs
    mass = 0.05
    MODULE
    {
        name = ModuleRCSFX
        thrusterPower = 1
        resourceName = MonoPropellant
        atmosphereCurve
        {
            key = 0 240
        }
    }
}");
        var map = RcsData.BuildByPartName(new[] { part });
        var entry = Assert.Single(map.Values);

        // ResolvedDirections should never return null.
        Assert.NotNull(entry.ResolvedDirections);
        Assert.Empty(entry.ResolvedDirections);
    }

    [Fact]
    public void BuildByPartName_reads_the_model_from_a_MODEL_child_node()
    {
        // Plan 144: current stock parts declare `MODEL { model = ... }`; reading only the PART key left 6 of 8 stock RCS
        // parts without a model and so without directions.
        var part = PartDefinition.Parse(@"
PART
{
    name = testRcs
    mass = 0.05
    MODEL
    {
        model = Some/Path/rcsModel
    }
    MODULE
    {
        name = ModuleRCSFX
        thrusterPower = 1
        resourceName = MonoPropellant
        thrusterTransformName = RCSthruster
        atmosphereCurve
        {
            key = 0 240
        }
    }
}");
        var entry = Assert.Single(RcsData.BuildByPartName(new[] { part }).Values);

        Assert.Equal("Some/Path/rcsModel", entry.ModelPath);
    }

    [Fact]
    public void Corpus_linearRcs_nozzle_position_is_resolved_and_near_the_part_origin()
    {
        // Plan 145: each nozzle carries its own position (metres, part body frame).
        var root = KspCorpus.InstallRoot;
        if (root == null) return;
        var gameData = System.IO.Path.Combine(root, "GameData");
        var (catalogue, _) = PartCatalogue.FromDirectory(gameData);
        var rcs = RcsData.ResolveDirections(RcsData.BuildByPartName(catalogue.Parts), root);
        var entry = rcs["linearRcs"];

        Assert.NotNull(entry.Positions);
        Assert.Equal(entry.ResolvedDirections.Count, entry.Positions!.Count);
        foreach (var p in entry.Positions)
        {
            var mag = System.Math.Sqrt(p.X * p.X + p.Y * p.Y + p.Z * p.Z);
            Assert.True(mag < 0.5, $"nozzle offset {mag:F3} m from the part origin");
        }
        System.Console.WriteLine($"linearRcs positions: {string.Join("; ", entry.Positions.Select(p => $"({p.X:F3},{p.Y:F3},{p.Z:F3})"))} modelScale {entry.ModelScale}");
    }
}
