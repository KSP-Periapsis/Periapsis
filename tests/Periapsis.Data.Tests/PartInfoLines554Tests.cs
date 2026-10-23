// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Xunit;

namespace Periapsis.Data.Tests;

/// <summary>Plan 554: the hover info lines of an engine, a tank and a pod, from their configs.</summary>
public class PartInfoLines554Tests
{
    [Fact]
    public void Engine_lists_mass_crash_temperature_thrust_isp_and_propellants()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = eng
                cost = 1100
                mass = 1.25
                crashTolerance = 7
                maxTemp = 2000
                skinMaxTemp = 2400
                bulkheadProfiles = size1
                MODULE
                {
                    name = ModuleEngines
                    maxThrust = 240
                    PROPELLANT { name = LiquidFuel }
                    PROPELLANT { name = Oxidizer }
                    atmosphereCurve
                    {
                        key = 0 310
                        key = 1 265
                    }
                }
            }
            """);
        var lines = PartInfoLines.For(def, "Engine");
        Assert.Equal("Engine", lines[0]);
        Assert.Contains("Cost 1,100", lines);
        Assert.Contains("Mass 1.25 t", lines);
        Assert.Contains("Size 1", lines);
        Assert.Contains("Crash tolerance 7 m/s", lines);
        Assert.Contains("Max temperature 2,000 K", lines);
        Assert.Contains("Skin max temperature 2,400 K", lines);
        Assert.Contains("Thrust 240 kN", lines);
        Assert.Contains("Isp 310 s vacuum, 265 s sea level", lines);
        Assert.Contains("Burns LiquidFuel, Oxidizer", lines);
    }

    [Fact]
    public void Tank_lists_resource_capacities()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = tank
                mass = 0.5
                maxTemp = 2000
                RESOURCE { name = LiquidFuel
                    maxAmount = 180 }
                RESOURCE { name = Oxidizer
                    maxAmount = 220 }
            }
            """);
        var lines = PartInfoLines.For(def, "Tank", "Cost 800");
        Assert.Contains("Cost 800", lines);
        Assert.Contains("LiquidFuel 180 units", lines);
        Assert.Contains("Oxidizer 220 units", lines);
        Assert.Contains("Crash tolerance 9 m/s", lines);
    }

    [Fact]
    public void Pod_lists_crew_and_electric_charge()
    {
        var def = PartDefinition.Parse("""
            PART
            {
                name = pod
                mass = 0.8
                CrewCapacity = 1
                maxTemp = 1200
                RESOURCE { name = ElectricCharge
                    maxAmount = 50 }
            }
            """);
        var lines = PartInfoLines.For(def, "Pod");
        Assert.Contains("Crew capacity 1", lines);
        Assert.Contains("ElectricCharge 50 units", lines);
        Assert.Contains("Max temperature 1,200 K", lines);
    }
}
