// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 083: pressing stage never deletes fuel. A dropped piece takes its own tanks with it, and a tank that
/// is still attached keeps its contents whatever its stage number says. Synthetic craft (not stock), real stock
/// densities (5 kg per unit; see AGENTS.md "Writing a flight test").
/// </summary>
public class StagingKeepsAttachedTanksTests
{
    private const string BodyText = """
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

    private const string Parts = """
        PART
        {
            name = test.pod
            title = Test Pod
            category = Pods
            mass = 0.8
        }
        PART
        {
            name = test.decoupler
            title = Test Decoupler
            category = Coupling
            mass = 0.05
            MODULE
            {
                name = ModuleDecouple
                ejectionForce = 10
            }
        }
        PART
        {
            name = test.tank
            title = Test Tank
            category = FuelTank
            mass = 0.1
            RESOURCE
            {
                name = LiquidFuel
                amount = 90
                maxAmount = 90
            }
            RESOURCE
            {
                name = Oxidizer
                amount = 110
                maxAmount = 110
            }
        }
        """;

    // Pod, upper tank, decoupler, lower tank. Both tanks are staged with the decoupler (istg = 1), so the old
    // rule emptied both when stage 1 fired; only the lower one is cut off.
    private const string DecouplerCraft = """
        ship = Staging Test
        version = periapsis-test
        type = VAB

        PART
        {
            part = test.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = test.tank_2
        }
        PART
        {
            part = test.tank_2
            pos = 0,-1,0
            rot = 0,0,0,1
            link = test.decoupler_3
            istg = 1
        }
        PART
        {
            part = test.decoupler_3
            pos = 0,-2,0
            rot = 0,0,0,1
            link = test.tank_4
            istg = 1
        }
        PART
        {
            part = test.tank_4
            pos = 0,-3,0
            rot = 0,0,0,1
            istg = 1
        }
        """;

    // Pod and one tank, no decoupler anywhere. The tank is mis-staged: its stage number is above the counter
    // after the press, but nothing cuts it off.
    private const string NoDecouplerCraft = """
        ship = Mis-staged Test
        version = periapsis-test
        type = VAB

        PART
        {
            part = test.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = test.tank_2
        }
        PART
        {
            part = test.tank_2
            pos = 0,-1,0
            rot = 0,0,0,1
            istg = 2
        }
        """;

    private static DemoFreePlaySession CreateSession(string craftText)
    {
        var catalogue = PartCatalogue.FromText(Parts);
        var densities = new Dictionary<string, double>
        {
            ["LiquidFuel"] = 5.0,
            ["Oxidizer"] = 5.0,
            ["ElectricCharge"] = 0.0,
        };
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-083-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "staging.craft");
        File.WriteAllText(craftPath, craftText);
        return DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres,
            bodiesConfigText: BodyText,
            spawnOnPad: false,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
    }

    private static double Propellant(DemoFreePlaySession session)
    {
        var total = 0.0;
        foreach (var vessel in session.World.Vessels)
        {
            if (vessel.Inventory is null)
                continue;
            total += vessel.Inventory.Tanks
                .Where(t => t.Definition.Name == "LiquidFuel" || t.Definition.Name == "Oxidizer")
                .Sum(t => t.Amount);
        }
        return total;
    }

    private static void Stage(DemoFreePlaySession session)
    {
        session.SetControls(session.CurrentControls with { Throttle = 0, StageRequested = true });
        session.Step(0.02);
        session.SetControls(session.CurrentControls with { StageRequested = false });
    }

    [Fact]
    public void Dropped_piece_takes_its_tank_full_and_total_propellant_is_conserved()
    {
        var session = CreateSession(DecouplerCraft);
        Assert.Equal(1, session.CurrentStage);
        var before = Propellant(session);
        Assert.Equal(400.0, before, precision: 6); // two tanks of 90 + 110

        Stage(session);

        Assert.Equal(2, session.World.Vessels.Count);
        var primary = session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex];
        var debris = session.World.Vessels[1 - DemoFreePlaySession.PrimaryVesselIndex];

        Assert.Contains(primary.AssemblyParts!, p => p.PartInstanceId == "test.pod_1");
        Assert.DoesNotContain(debris.AssemblyParts!, p => p.PartInstanceId == "test.pod_1");

        // The lower tank is on the debris, full.
        var debrisTanks = debris.Inventory!.Tanks;
        Assert.Equal(2, debrisTanks.Count);
        Assert.All(debrisTanks, t =>
        {
            Assert.Equal("test.tank_4", t.OwnerPartInstanceId);
            Assert.True(System.Math.Abs(t.Amount - t.MaxAmount) < 1e-6);
        });

        // The upper tank is still on the primary, full.
        var primaryTanks = primary.Inventory!.Tanks;
        Assert.Equal(2, primaryTanks.Count);
        Assert.All(primaryTanks, t =>
        {
            Assert.Equal("test.tank_2", t.OwnerPartInstanceId);
            Assert.True(System.Math.Abs(t.Amount - t.MaxAmount) < 1e-6);
        });

        Assert.True(System.Math.Abs(Propellant(session) - before) < 1e-6,
            $"propellant before {before}, after {Propellant(session)}");
    }

    [Fact]
    public void Mis_staged_attached_tank_keeps_its_contents()
    {
        var session = CreateSession(NoDecouplerCraft);
        Assert.Equal(2, session.CurrentStage);
        var before = Propellant(session);
        Assert.Equal(200.0, before, precision: 6);

        Stage(session);

        Assert.Equal(1, session.CurrentStage);
        Assert.Single(session.World.Vessels);
        var tanks = session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Inventory!.Tanks;
        Assert.Equal(2, tanks.Count);
        Assert.All(tanks, t =>
        {
            Assert.Equal("test.tank_2", t.OwnerPartInstanceId);
            Assert.True(System.Math.Abs(t.Amount - t.MaxAmount) < 1e-6);
        });
        Assert.True(System.Math.Abs(Propellant(session) - before) < 1e-6);
    }
}
