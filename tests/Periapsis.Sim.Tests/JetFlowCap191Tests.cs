// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Tests;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Resources;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 191: jet thrust follows the engine's <c>flowMultCap</c>. Expected numbers are the reference table of
/// <c>docs/plans/191-jet-flow-cap.md</c> (OBS-2026-10-12 §1, <c>[P]</c>), typed in as literals: not recomputed from
/// the formula under test.
/// </summary>
[Trait("Tier", "Install")]
public class JetFlowCap191Tests
{
    private readonly ITestOutputHelper _out;
    public JetFlowCap191Tests(ITestOutputHelper o) => _out = o;

    // Air at 500 m: density 1.0585 kg/m3 (the table's), against the fixed 1.225 reference.
    private const double Density = 1.0585;

    // Mach, velCurve, atm*vel (uncapped product), capped multiplier's thrust per engine (N).
    private static readonly (double Mach, double Vel, double Product, double ThrustN)[] Rows =
    {
        (0.9, 2.1562, 1.870, 243_094),
        (1.1, 2.6348, 2.285, 277_298),
        (1.5, 3.4998, 3.035, 313_457),
        (2.0, 4.6422, 4.026, 347_416),
        (2.5, 5.4080, 4.690, 364_548),
    };

    private static StockEngineSpec? LoadTurbofan()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) return null;
        var gameData = Path.Combine(root, "GameData");
        if (!Directory.Exists(gameData)) return null;
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        Assert.True(catalogue.TryGet("turboFanEngine", out var def));
        Assert.True(DemoEngineModule.TryParseStockEngine(def!, out var spec));
        return spec;
    }

    [InstallFact]
    public void Turbofan_matches_reference_table_per_row()
    {
        var spec = LoadTurbofan();
        if (spec == null) { _out.WriteLine("no install"); return; }

        Assert.Equal(2.0, spec.FlowMultCap!.Value, 1e-9);
        var density = Density / JetThrust.ReferenceDensityKgPerM3;
        var term = new JetEngineTerm(spec.MaxThrustNewtons, spec.VelCurve, spec.AtmCurve, spec.FlowMultCap);
        Assert.Equal(0.8673, spec.AtmCurve!.Evaluate(density), 1e-4);

        foreach (var (mach, vel, product, thrust) in Rows)
        {
            Assert.Equal(vel, spec.VelCurve!.Evaluate(mach), 1e-4);
            var cond = new JetConditions(mach, density);
            Assert.Equal(product, JetThrust.UncappedScale(term, cond), 2e-3);
            var delivered = spec.MaxThrustNewtons * JetThrust.EngineScale(term, cond);
            _out.WriteLine($"Mach {mach}: computed {delivered:F0} N, table {thrust} N, diff {100 * (delivered - thrust) / thrust:F3} %");
            Assert.InRange(delivered, thrust * 0.998, thrust * 1.002);
        }
    }

    [InstallFact]
    public void Below_cap_scale_is_unchanged()
    {
        var spec = LoadTurbofan();
        if (spec == null) { _out.WriteLine("no install"); return; }

        // Mach 0.9 row: product 1.870 < cap 2, thrust 243,094 N means multiplier 1.870 uncapped.
        var term = new JetEngineTerm(spec.MaxThrustNewtons, spec.VelCurve, spec.AtmCurve, spec.FlowMultCap);
        var cond = new JetConditions(0.9, Density / JetThrust.ReferenceDensityKgPerM3);
        Assert.Equal(1.870, JetThrust.EngineScale(term, cond), 2e-3);
        Assert.Equal(JetThrust.UncappedScale(term, cond), JetThrust.EngineScale(term, cond), 1e-12);
    }

    [InstallFact]
    public void Engine_without_cap_is_uncapped()
    {
        var spec = LoadTurbofan();
        if (spec == null) { _out.WriteLine("no install"); return; }

        var term = new JetEngineTerm(spec.MaxThrustNewtons, spec.VelCurve, spec.AtmCurve, null);
        var cond = new JetConditions(2.5, Density / JetThrust.ReferenceDensityKgPerM3);
        Assert.Equal(4.690, JetThrust.EngineScale(term, cond), 2e-3);
    }

    [InstallFact]
    public void Flow_cap_key_parses_and_absent_is_null()
    {
        var withCap = PartDefinition.Parse(@"
PART
{
    name = capTest
    MODULE
    {
        name = ModuleEngines
        maxThrust = 130
        flowMultCap = 2
        atmosphereCurve
        {
            key = 0 4000
            key = 1 4000
        }
    }
}");
        Assert.True(DemoEngineModule.TryParseStockEngine(withCap, out var a));
        Assert.Equal(2.0, a!.FlowMultCap!.Value, 1e-9);

        var without = PartDefinition.Parse(@"
PART
{
    name = noCapTest
    MODULE
    {
        name = ModuleEngines
        maxThrust = 130
        atmosphereCurve
        {
            key = 0 4000
            key = 1 4000
        }
    }
}");
        Assert.True(DemoEngineModule.TryParseStockEngine(without, out var b));
        Assert.Null(b!.FlowMultCap);
    }
}
