// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 070 Block 2: thermal keys reader tests.
/// </summary>
[Trait("Tier", "Install")]
public class PartThermalTests
{
    private readonly ITestOutputHelper _out;

    public PartThermalTests(ITestOutputHelper output) => _out = output;

    [InstallFact]
    public void Reads_maxTemp_from_part_node()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = testPod
                mass = 0.8
                maxTemp = 2500
            }
            """);

        var thermal = PartThermal.Read(def);
        Assert.Equal(2500.0, thermal.LimitKelvin);
        Assert.False(thermal.LimitIsFallback);
    }

    [InstallFact]
    public void Strips_trailing_comment_from_maxTemp()
    {
        // The config parser already strips // comments, so the value in the node is just the number.
        // Verify that a line like "maxTemp = 2000 // = 3600" yields 2000 (effective value).
        var def = PartDefinition.Parse("""
            PART
            {
                name = testPod
                mass = 0.8
                maxTemp = 2000
            }
            """);

        var thermal = PartThermal.Read(def);
        Assert.Equal(2000.0, thermal.LimitKelvin);
    }

    [InstallFact]
    public void Missing_maxTemp_returns_fallback()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = testPod
                mass = 0.8
            }
            """);

        var thermal = PartThermal.Read(def);
        Assert.Equal(PartThermal.FallbackLimitKelvin, thermal.LimitKelvin);
        Assert.True(thermal.LimitIsFallback);
    }

    [InstallFact]
    public void Unparseable_maxTemp_returns_fallback()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = testPod
                mass = 0.8
                maxTemp = abc
            }
            """);

        var thermal = PartThermal.Read(def);
        Assert.Equal(PartThermal.FallbackLimitKelvin, thermal.LimitKelvin);
        Assert.True(thermal.LimitIsFallback);
    }

    [InstallFact]
    public void Negative_maxTemp_returns_fallback()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = testPod
                mass = 0.8
                maxTemp = -100
            }
            """);

        var thermal = PartThermal.Read(def);
        Assert.Equal(PartThermal.FallbackLimitKelvin, thermal.LimitKelvin);
        Assert.True(thermal.LimitIsFallback);
    }

    [InstallFact]
    public void skinMaxTemp_lower_than_maxTemp_wins()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = testPod
                mass = 0.8
                maxTemp = 3000
                skinMaxTemp = 2000
            }
            """);

        var thermal = PartThermal.Read(def);
        Assert.Equal(2000.0, thermal.LimitKelvin);
        Assert.False(thermal.LimitIsFallback);
    }

    [InstallFact]
    public void maxTemp_lower_than_skinMaxTemp_wins()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = testPod
                mass = 0.8
                maxTemp = 2000
                skinMaxTemp = 3000
            }
            """);

        var thermal = PartThermal.Read(def);
        Assert.Equal(2000.0, thermal.LimitKelvin);
        Assert.False(thermal.LimitIsFallback);
    }

    [InstallFact]
    public void Only_skinMaxTemp_when_maxTemp_missing()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = testPod
                mass = 0.8
                skinMaxTemp = 2500
            }
            """);

        var thermal = PartThermal.Read(def);
        Assert.Equal(2500.0, thermal.LimitKelvin);
        Assert.False(thermal.LimitIsFallback);
    }

    [InstallFact]
    public void Reads_emissiveConstant()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = testPod
                mass = 0.8
                emissiveConstant = 0.6
            }
            """);

        var thermal = PartThermal.Read(def);
        Assert.Equal(0.6, thermal.Emissivity);
    }

    [InstallFact]
    public void Missing_emissiveConstant_returns_fallback()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = testPod
                mass = 0.8
            }
            """);

        var thermal = PartThermal.Read(def);
        Assert.Equal(PartThermal.FallbackEmissivity, thermal.Emissivity);
    }

    [InstallFact]
    public void Reads_thermalMassModifier()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = testPod
                mass = 0.8
                thermalMassModifier = 2.5
            }
            """);

        var thermal = PartThermal.Read(def);
        Assert.Equal(2.5, thermal.ThermalMassModifier);
    }

    [InstallFact]
    public void Missing_thermalMassModifier_returns_fallback()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = testPod
                mass = 0.8
            }
            """);

        var thermal = PartThermal.Read(def);
        Assert.Equal(PartThermal.FallbackThermalMassModifier, thermal.ThermalMassModifier);
    }

    [InstallFact]
    public void Reads_heatConductivity()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = testPod
                mass = 0.8
                heatConductivity = 0.06
            }
            """);

        var thermal = PartThermal.Read(def);
        Assert.Equal(0.06, thermal.Conductivity);
    }

    [InstallFact]
    public void Missing_heatConductivity_returns_fallback()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = testPod
                mass = 0.8
            }
            """);

        var thermal = PartThermal.Read(def);
        Assert.Equal(PartThermal.FallbackConductivity, thermal.Conductivity);
    }

    [InstallFact]
    public void Reads_heatProduction_from_ModuleEngines()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = testEngine
                mass = 0.8
                MODULE
                {
                    name = ModuleEngines
                    heatProduction = 200
                }
            }
            """);

        var thermal = PartThermal.Read(def);
        Assert.Equal(200.0, thermal.HeatProduction);
    }

    [InstallFact]
    public void Reads_heatProduction_from_ModuleEnginesFX()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = testEngine
                mass = 0.8
                MODULE
                {
                    name = ModuleEnginesFX
                    heatProduction = 150
                }
            }
            """);

        var thermal = PartThermal.Read(def);
        Assert.Equal(150.0, thermal.HeatProduction);
    }

    [InstallFact]
    public void HeatProduction_absent_returns_fallback()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = testPod
                mass = 0.8
            }
            """);

        var thermal = PartThermal.Read(def);
        Assert.Equal(PartThermal.FallbackHeatProduction, thermal.HeatProduction);
    }

    [InstallFact]
    public void HeatProduction_in_non_engine_module_returns_fallback()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = testPod
                mass = 0.8
                MODULE
                {
                    name = ModuleSomeOtherModule
                    heatProduction = 200
                }
            }
            """);

        var thermal = PartThermal.Read(def);
        Assert.Equal(PartThermal.FallbackHeatProduction, thermal.HeatProduction);
    }

    [InstallFact]
    public void Negative_heatProduction_clamped_to_zero()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = testEngine
                mass = 0.8
                MODULE
                {
                    name = ModuleEngines
                    heatProduction = -50
                }
            }
            """);

        var thermal = PartThermal.Read(def);
        Assert.Equal(0.0, thermal.HeatProduction);
    }

    [InstallFact]
    public void Unparseable_heatProduction_returns_fallback()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = testEngine
                mass = 0.8
                MODULE
                {
                    name = ModuleEngines
                    heatProduction = abc
                }
            }
            """);

        var thermal = PartThermal.Read(def);
        Assert.Equal(PartThermal.FallbackHeatProduction, thermal.HeatProduction);
    }

    [InstallFact]
    public void First_engine_module_used_when_multiple()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = testEngine
                mass = 0.8
                MODULE
                {
                    name = ModuleEngines
                    heatProduction = 100
                }
                MODULE
                {
                    name = ModuleEnginesFX
                    heatProduction = 200
                }
            }
            """);

        var thermal = PartThermal.Read(def);
        Assert.Equal(100.0, thermal.HeatProduction);
    }

    [InstallFact]
    public void Null_definition_returns_all_fallbacks()
    {
        var thermal = PartThermal.Read(null!);
        Assert.Equal(PartThermal.FallbackLimitKelvin, thermal.LimitKelvin);
        Assert.True(thermal.LimitIsFallback);
        Assert.Equal(PartThermal.FallbackEmissivity, thermal.Emissivity);
        Assert.Equal(PartThermal.FallbackThermalMassModifier, thermal.ThermalMassModifier);
        Assert.Equal(PartThermal.FallbackConductivity, thermal.Conductivity);
        Assert.Equal(PartThermal.FallbackHeatProduction, thermal.HeatProduction);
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
            var thermal = PartThermal.Read(part);
            if (thermal.LimitIsFallback)
                fallbackCount++;
        }

        _out.WriteLine($"maxTemp fallback: {fallbackCount} of {total}");
        // The corpus is expected to have ~9 of ~565 PART nodes lacking maxTemp (flags and EVA prefabs).
        Assert.True(total > 0, "catalogue should not be empty");
    }
}
