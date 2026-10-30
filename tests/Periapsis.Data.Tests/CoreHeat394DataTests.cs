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
[Trait("Tier", "Install")]
public class CoreHeat394DataTests
{
    private readonly ITestOutputHelper _out;

    public CoreHeat394DataTests(ITestOutputHelper output) => _out = output;

    private static double CoreHeatModelCurveAt(System.Collections.Generic.IReadOnlyList<Periapsis.Sim.Curves.Keyframe> curve, double x) =>
        new Periapsis.Sim.Curves.HermiteCurve(curve).Evaluate(x);

    [InstallFact]
    public void The_drills_and_processors_name_their_core_goal_shutdown_and_efficiency_curve()
    {
        var root = KspCorpus.InstallRootRequired;
        var gameData = Path.Combine(root, "GameData");
        Assert.True(Directory.Exists(gameData), "missing in the install: " + gameData);
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);

        var withCore = catalogue.Parts.Where(p => CoreHeatData.ReadPart(p) is not null).Select(p => p.JoinKey).ToList();
        _out.WriteLine($"parts with a ModuleCoreHeat naming CoreTempGoal: {withCore.Count} of {catalogue.Parts.Count}: {string.Join(", ", withCore)}");

        var byName = catalogue.ByName;
        void Check(string part, double goal, double shutdown, double maxCoolant, double massTonnes)
        {
            var spec = CoreHeatData.ReadPart(byName[part])!.Value;
            Assert.Equal(goal, spec.GoalKelvin);
            Assert.Equal(shutdown, spec.ShutdownKelvin);
            Assert.Equal(maxCoolant, spec.MaxCoolantKw);
            Assert.Equal(massTonnes, spec.MassTonnes, 9);
            Assert.Equal(0.1, spec.CoreToPartRatio, 9);
        }
        // docs/25 §12.1: the five cores' goals, shutdown temperatures, MaxCoolant and masses.
        Check("MiniDrill", 500, 1000, 50, 0.25);
        Check("RadialDrill", 500, 1000, 100, 1.25);
        Check("ISRU", 1000, 4000, 200, 4.25);
        Check("MiniISRU", 1000, 1500, 75, 1.25);
        Check("rtg", 350, 10000, 0, 0.08);
        Assert.Equal(5, withCore.Count);

        // docs/25 §12.3: the heat curve of a part's modules (MiniDrill 2500 at its goal) and the RTG's passive curve (25000 at 0 K, 0 at 350 K).
        var mini = CoreHeatData.ReadPart(byName["MiniDrill"])!.Value;
        Assert.Equal(2500.0, CoreHeatModelCurveAt(mini.TemperatureModifier!, 500), 9);
        Assert.Null(mini.PassiveEnergy);
        var rtg = CoreHeatData.ReadPart(byName["rtg"])!.Value;
        Assert.Null(rtg.TemperatureModifier);
        Assert.Equal(new[] { 0.0, 200.0, 250.0, 300.0, 350.0 }, rtg.PassiveEnergy!.Select(k => k.Time).ToArray());
        Assert.Equal(new[] { 25000.0, 10000.0, 50.0, 25.0, 0.0 }, rtg.PassiveEnergy!.Select(k => k.Value).ToArray());

        // docs/25 §12.2: the six core radiators' maxEnergyTransfer, overcoolFactor, reach and whether they fold.
        var radiators = CoreRadiatorData.BuildByPartName(catalogue.Parts);
        Assert.Equal(6, radiators.Count);
        void CheckRadiator(string part, double transfer, bool parentOnly, bool folds)
        {
            var r = radiators[part];
            Assert.Equal(transfer, r.MaxEnergyTransfer);
            Assert.Equal(0.25, r.OvercoolFactor, 9);
            Assert.True(r.IsCoreRadiator);
            Assert.Equal(parentOnly, r.ParentCoolingOnly);
            Assert.Equal(folds, r.Deployable);
        }
        CheckRadiator("foldingRadSmall", 2500, false, true);
        CheckRadiator("foldingRadMed", 12500, false, true);
        CheckRadiator("foldingRadLarge", 50000, false, true);
        CheckRadiator("radPanelSm", 2500, true, false);
        CheckRadiator("radPanelEdge", 7500, true, false);
        CheckRadiator("radPanelLg", 10000, true, false);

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
