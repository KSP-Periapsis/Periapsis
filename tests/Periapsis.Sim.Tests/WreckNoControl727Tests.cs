// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using SimWorld = Periapsis.Sim.World.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 727: when the controlled craft loses its last command part it takes no input: no attitude, throttle, staging or action; the throttle goes to
/// zero (engines cut). Fixture per AGENTS.md: pad launch on a rotating body, a physics config, real fuel mass (stock density, 5 kg/unit).
/// A craft with no charge storage at all was the case that kept control ("not judged"), so it is tested beside one with a battery.
/// </summary>
public class WreckNoControl727Tests
{
    private const int P = DemoFreePlaySession.PrimaryVesselIndex;

    private const string BodiesText = """
        BODY
        {
            id = 2
            name = Earth
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 0
            rotPeriod = 21600
        }
        """;

    private const string PartsText = """
        PART
        {
            name = demo.cockpit
            title = Demo Cockpit
            category = Pods
            mass = 0.5
            MODULE
            {
                name = ModuleCommand
                minimumCrew = 0
            }
        }
        PART
        {
            name = demo.tank
            title = Demo Tank
            category = FuelTank
            mass = 0.1
            RESOURCE
            {
                name = LiquidFuel
                amount = 400
                maxAmount = 400
                flowMode = ALL_VESSEL
            }
        }
        PART
        {
            name = demo.battery
            title = Demo Battery
            category = Power
            mass = 0.02
            RESOURCE
            {
                name = ElectricCharge
                amount = 100
                maxAmount = 100
                flowMode = ALL_VESSEL
            }
        }
        """;

    private const string ResourcesText = """
        RESOURCE_DEFINITION
        {
            name = LiquidFuel
            density = 0.005
        }
        RESOURCE_DEFINITION
        {
            name = ElectricCharge
            density = 0
        }
        """;

    private static readonly string NoBatteryCraft = Craft(
        "part = demo.cockpit_1\npos = 0,0,0\nrot = 0,0,0,1\nlink = demo.tank_2",
        "part = demo.tank_2\npos = 0,-1,0\nrot = 0,0,0,1\nlink = demo.cockpit_1");

    private static readonly string BatteryCraft = Craft(
        "part = demo.cockpit_1\npos = 0,0,0\nrot = 0,0,0,1\nlink = demo.tank_2\nlink = demo.battery_3",
        "part = demo.tank_2\npos = 0,-1,0\nrot = 0,0,0,1\nlink = demo.cockpit_1",
        "part = demo.battery_3\npos = 0.5,0,0\nrot = 0,0,0,1\nlink = demo.cockpit_1");

    private static string Craft(params string[] partLines)
    {
        var text = "ship = Wreck Test\nversion = periapsis-test\ntype = VAB\n";
        foreach (var p in partLines)
            text += "\nPART\n{\n" + p + "\n}\n";
        return text;
    }

    private static DemoFreePlaySession Session(string craftText)
    {
        var catalogue = PartCatalogue.FromText(PartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(ResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-727-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "wreck727.craft");
        File.WriteAllText(craftPath, craftText);
        var s = DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: 0,
            bodiesConfigText: BodiesText,
            spawnOnPad: true,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        s.SasRuleEnforced = false;
        return s;
    }

    private static void Run(DemoFreePlaySession s, int steps)
    {
        for (var i = 0; i < steps; i++)
            s.Step(0.02);
    }

    private static void Hammer(DemoFreePlaySession s)
    {
        s.SetControls(s.CurrentControls with
        {
            Throttle = 1.0, PitchRate = 0.5, YawRate = 0.5, RollRate = 0.5,
            TranslateRight = 1, TranslateUp = 1, TranslateForward = 1, StageRequested = true, WheelSteer = 1, Brake = 1,
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Without_a_command_part_no_input_reaches_the_craft_and_the_throttle_is_zero(bool withBattery)
    {
        var s = Session(withBattery ? BatteryCraft : NoBatteryCraft);
        s.SetControls(s.CurrentControls with { Throttle = 0.6 });
        Run(s, 3);
        Assert.True(s.HasControlAuthority);
        Assert.False(s.HasLostCommand);
        Assert.Equal(0.6, s.CurrentControls.Throttle, 9);

        // The cockpit is destroyed (as the thermal path does it); the rest of the craft goes on.
        var ended = new List<FlightEndedEvent>();
        s.FlightEnded += ended.Add;
        Assert.Equal(1, s.OverheatCommandParts());
        Assert.NotNull(s.LastOverheat);
        Hammer(s);
        Run(s, 2);

        Assert.Equal(FlightEndCause.CommandLost, Assert.Single(ended).Cause);
        Assert.True(s.HasLostCommand);
        Assert.False(s.HasControlAuthority);
        Assert.Equal(DemoFreePlaySession.NoCommandNoControlMessage, s.ControlLostReason);
        var c = s.CurrentControls;
        Assert.Equal(0.0, c.Throttle, 9);
        Assert.Equal(0.0, c.PitchRate, 9);
        Assert.Equal(0.0, c.YawRate, 9);
        Assert.Equal(0.0, c.RollRate, 9);
        Assert.Equal(0.0, c.TranslateRight, 9);
        Assert.Equal(0.0, c.TranslateUp, 9);
        Assert.Equal(0.0, c.TranslateForward, 9);
        Assert.False(c.StageRequested);
        Assert.Equal(0.0, c.WheelSteer, 9);
        Assert.Equal(0.0, c.Brake, 9);

        // Still zero while the player keeps asking, and actions are refused.
        Hammer(s);
        Run(s, 5);
        Assert.Equal(0.0, s.CurrentControls.Throttle, 9);
        Assert.NotNull(s.ControlRefusal(Periapsis.Sim.CommNet.ControlAction.ActionGroup));
        var part = s.World.Vessels[P].AssemblyParts![0].PartInstanceId;
        Assert.Equal(DemoFreePlaySession.NoCommandNoControlMessage, s.ExecuteAction(P, part, DemoFreePlaySession.ActionToggleGear));
    }

    [Fact]
    public void A_craft_that_keeps_its_command_part_keeps_control_when_another_part_goes()
    {
        var s = Session(BatteryCraft);
        var tank = s.World.Vessels[P].AssemblyParts!.First(p => p.PartName == "demo_tank").PartInstanceId;
        s.World.RemoveParts(P, new[] { tank }, new Dictionary<string, double>());
        s.SetControls(s.CurrentControls with { Throttle = 0.6, PitchRate = 0.5 });
        Run(s, 3);
        Assert.False(s.HasLostCommand);
        Assert.True(s.HasControlAuthority);
        Assert.Equal(0.6, s.CurrentControls.Throttle, 9);
    }
}
