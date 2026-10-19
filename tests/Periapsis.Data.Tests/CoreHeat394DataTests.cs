// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using System.Linq;
using Periapsis.Data.Parts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 394: the core-heat reader and the converters' and drills' <c>ThermalEfficiency</c> curves against the install's configs. Expected
/// numbers are literals from docs/25 §2 and §4.2 (the census), not from the reader.
/// </summary>
public class CoreHeat394DataTests
{
    private readonly ITestOutputHelper _out;

    public CoreHeat394DataTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void The_drills_and_processors_name_their_core_goal_shutdown_and_efficiency_curve()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) return;
        var gameData = Path.Combine(root, "GameData");
        if (!Directory.Exists(gameData)) return;
        var (catalogue, _) = PartCatalogue.FromDirectory(gameData);

        var withCore = catalogue.Parts.Where(p => CoreHeatData.ReadPart(p) is not null).Select(p => p.JoinKey).ToList();
        _out.WriteLine($"parts with a ModuleCoreHeat naming CoreTempGoal: {withCore.Count} of {catalogue.Parts.Count}: {string.Join(", ", withCore)}");

        var byName = catalogue.ByName;
        Assert.Equal(new CoreHeatSpec(500, 1000), CoreHeatData.ReadPart(byName["MiniDrill"]));
        Assert.Equal(new CoreHeatSpec(500, 1000), CoreHeatData.ReadPart(byName["RadialDrill"]));
        Assert.Equal(new CoreHeatSpec(1000, 4000), CoreHeatData.ReadPart(byName["ISRU"]));
        Assert.Equal(new CoreHeatSpec(1000, 1500), CoreHeatData.ReadPart(byName["MiniISRU"]));

        // Every modelled drill and processor module carries a curve whose maximum is 1 (docs/25 §2, §4.2).
        var drills = ResourceHarvesterData.BuildByPartName(catalogue.Parts);
        var modules = ResourceConverterData.BuildModulesByPartName(catalogue.Parts);
        var curves = drills.Values.SelectMany(v => v.Select(m => m.ThermalEfficiency))
            .Concat(new[] { "ISRU", "MiniISRU" }.SelectMany(n => modules[n].Select(m => m.ThermalEfficiency))).ToList();
        Assert.Equal(2 + 8, curves.Count);
        Assert.All(curves, c =>
        {
            Assert.NotNull(c);
            Assert.Equal(1.0, c!.Max(k => k.Value), 9);
        });

        // The drills' curve: 0.1, 0.1, 1, 0.1, 0 at 0, 250, 500, 750 and 1000 K.
        var miniCurve = drills["MiniDrill"].Single().ThermalEfficiency!;
        Assert.Equal(new[] { 0.0, 250.0, 500.0, 750.0, 1000.0 }, miniCurve.Select(k => k.Time).ToArray());
        Assert.Equal(new[] { 0.1, 0.1, 1.0, 0.1, 0.0 }, miniCurve.Select(k => k.Value).ToArray());

        // Fuel cells name no curve: their output is not scaled.
        var fuelCell = ResourceConverterData.ReadModules(byName["FuelCell"]);
        Assert.NotEmpty(fuelCell);
        Assert.All(fuelCell, m => Assert.Null(m.ThermalEfficiency));
    }
}
