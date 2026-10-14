// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;

namespace Periapsis.Sim.Tests;

/// <summary>Tests for Block 2 — stock engine module parsing.</summary>
public class StockEngineSpecTests
{
    [Fact]
    public void TryParseStockEngine_ModuleEngines_all_fields()
    {
        var text = @"
PART
{
    name = testEngine
    mass = 1.0
    MODULE
    {
        name = ModuleEngines
        maxThrust = 215
        atmosphereCurve
        {
            key = 0 345
            key = 1 290
        }
        thrustVectorTransformName = thrustTransform
        engineType = LiquidFuel
        PROPELLANT
        {
            name = LiquidFuel
            ratio = 0.9
            flowMode = StagePriority
        }
        PROPELLANT
        {
            name = Oxidizer
            ratio = 1.1
            flowMode = StagePriority
        }
    }
}";
        var def = PartDefinition.Parse(text);
        var found = DemoEngineModule.TryParseStockEngine(def, out var spec);

        Assert.True(found);
        Assert.NotNull(spec);
        Assert.Equal(215.0, spec.MaxThrustKiloNewtons);
        Assert.Equal(215000.0, spec.MaxThrustNewtons);
        Assert.Equal(345.0, spec.VacuumIspSeconds);
        Assert.Equal(290.0, spec.SeaLevelIspSeconds);
        Assert.Equal("thrustTransform", spec.ThrustVectorTransformName);
        Assert.Equal("LiquidFuel", spec.EngineType);
        Assert.Equal(2, spec.Propellants.Count);
        Assert.Equal("LiquidFuel", spec.Propellants[0].Name);
        Assert.Equal(0.9, spec.Propellants[0].Ratio);
        Assert.Equal("Oxidizer", spec.Propellants[1].Name);
        Assert.Equal(1.1, spec.Propellants[1].Ratio);
    }

    [Fact]
    public void TryParseStockEngine_ModuleEnginesFX()
    {
        var text = @"
PART
{
    name = fxEngine
    mass = 1.0
    MODULE
    {
        name = ModuleEnginesFX
        maxThrust = 100
        atmosphereCurve
        {
            key = 0 330
            key = 1 280
        }
        thrustVectorTransformName = obj_gimbal
        engineType = LiquidFuel
        PROPELLANT
        {
            name = LiquidFuel
            ratio = 0.9
        }
        PROPELLANT
        {
            name = Oxidizer
            ratio = 1.1
        }
    }
}";
        var def = PartDefinition.Parse(text);
        var found = DemoEngineModule.TryParseStockEngine(def, out var spec);

        Assert.True(found);
        Assert.NotNull(spec);
        Assert.Equal(100.0, spec.MaxThrustKiloNewtons);
        Assert.Equal(330.0, spec.VacuumIspSeconds);
        Assert.Equal(280.0, spec.SeaLevelIspSeconds);
        Assert.Equal("obj_gimbal", spec.ThrustVectorTransformName);
    }

    [Fact]
    public void TryParseStockEngine_no_engine_module_returns_false()
    {
        var text = @"
PART
{
    name = notAnEngine
    mass = 1.0
    MODULE
    {
        name = ModuleJettison
        jettisonName = fairing
    }
}";
        var def = PartDefinition.Parse(text);
        var found = DemoEngineModule.TryParseStockEngine(def, out var spec);

        Assert.False(found);
        Assert.Null(spec);
    }

    [Fact]
    public void TryParseStockEngine_no_modules_at_all_returns_false()
    {
        var text = @"
PART
{
    name = barePart
    mass = 0.5
}";
        var def = PartDefinition.Parse(text);
        var found = DemoEngineModule.TryParseStockEngine(def, out var spec);

        Assert.False(found);
        Assert.Null(spec);
    }

    [Fact]
    public void TryParseStockEngine_sea_level_defaults_to_vacuum_when_absent()
    {
        var text = @"
PART
{
    name = vacuumOnly
    mass = 1.0
    MODULE
    {
        name = ModuleEngines
        maxThrust = 60
        atmosphereCurve
        {
            key = 0 345
        }
        engineType = LiquidFuel
    }
}";
        var def = PartDefinition.Parse(text);
        var found = DemoEngineModule.TryParseStockEngine(def, out var spec);

        Assert.True(found);
        Assert.NotNull(spec);
        Assert.Equal(345.0, spec.VacuumIspSeconds);
        Assert.Equal(345.0, spec.SeaLevelIspSeconds);
    }

    [Fact]
    public void TryParseStockEngine_commented_out_gimbal_does_not_activate()
    {
        // A part with a real engine module AND a commented-out gimbal module.
        // The engine should parse fine; the commented-out gimbal is invisible.
        var text = @"
PART
{
    name = engineWithCommentedGimbal
    mass = 1.0
    MODULE
    {
        name = ModuleEngines
        maxThrust = 200
        atmosphereCurve
        {
            key = 0 300
            key = 1 250
        }
        engineType = LiquidFuel
    }
    //MODULE
    //{
    //    name = ModuleGimbal
    //    gimbalTransformName = engine
    //    gimbalRange = 5
    //}
}";
        var def = PartDefinition.Parse(text);

        // Engine parses fine
        var foundEngine = DemoEngineModule.TryParseStockEngine(def, out var spec);
        Assert.True(foundEngine);
        Assert.NotNull(spec);
        Assert.Equal(200.0, spec.MaxThrustKiloNewtons);

        // Commented-out gimbal is invisible to the parser
        var foundGimbal = EnginePartData.TryParseGimbal(def, out var gimbalSpecs);
        Assert.False(foundGimbal);
        Assert.Empty(gimbalSpecs);
    }

    [Fact]
    public void TryParseStockEngine_solid_fuel_engine_type()
    {
        var text = @"
PART
{
    name = solidBooster
    mass = 1.0
    MODULE
    {
        name = ModuleEnginesFX
        maxThrust = 227
        atmosphereCurve
        {
            key = 0 220
            key = 1 190
        }
        engineType = SolidFuel
        PROPELLANT
        {
            name = SolidFuel
            ratio = 1.0
        }
    }
}";
        var def = PartDefinition.Parse(text);
        var found = DemoEngineModule.TryParseStockEngine(def, out var spec);

        Assert.True(found);
        Assert.NotNull(spec);
        Assert.Equal("SolidFuel", spec.EngineType);
        Assert.Single(spec.Propellants);
        Assert.Equal("SolidFuel", spec.Propellants[0].Name);
    }
}
