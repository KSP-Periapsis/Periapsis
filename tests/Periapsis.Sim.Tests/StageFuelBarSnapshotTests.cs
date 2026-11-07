// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 085: <c>FlightHudSnapshot.CurrentStageFuelFraction</c> and the lit stage row read the tank group the
/// running engine drops next, not every tank on the vessel. Synthetic craft with real stock densities
/// (see AGENTS.md "Writing a flight test").
/// </summary>
public class StageFuelBarSnapshotTests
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
            name = test.engine
            title = Test Engine
            category = Engine
            mass = 0.5
            MODULE
            {
                name = ModuleEngines
                maxThrust = 200
                atmosphereCurve
                {
                    key = 0 350
                    key = 1 280
                }
                PROPELLANT
                {
                    name = LiquidFuel
                    ratio = 1.0
                }
            }
        }
        PART
        {
            name = test.tankhalf
            title = Half Tank
            category = FuelTank
            mass = 0.1
            RESOURCE
            {
                name = LiquidFuel
                amount = 45
                maxAmount = 90
            }
        }
        PART
        {
            name = test.tankfull
            title = Full Tank
            category = FuelTank
            mass = 0.1
            RESOURCE
            {
                name = LiquidFuel
                amount = 90
                maxAmount = 90
            }
        }
        """;

    // Pod, half-full tank (tank stage 2), full tank (tank stage 1), engine (stage 2). No decoupler, so one
    // feed section holds both tanks. Whole-vessel fuel is 135/180 = 0.75; the group that drops next (stage 2)
    // is 45/90 = 0.5.
    private const string Craft = """
        ship = Fuel Bar Test
        version = periapsis-test
        type = VAB

        PART
        {
            part = test.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = test.tankhalf_2
        }
        PART
        {
            part = test.tankhalf_2
            pos = 0,-1,0
            rot = 0,0,0,1
            link = test.tankfull_3
            istg = 2
        }
        PART
        {
            part = test.tankfull_3
            pos = 0,-2,0
            rot = 0,0,0,1
            link = test.engine_4
            istg = 1
        }
        PART
        {
            part = test.engine_4
            pos = 0,-3,0
            rot = 0,0,0,1
            istg = 2
        }
        """;

    private static DemoFreePlaySession CreateSession()
    {
        var densities = new Dictionary<string, double>
        {
            ["LiquidFuel"] = 5.0,
            ["Oxidizer"] = 5.0,
            ["ElectricCharge"] = 0.0,
        };
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-085-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "fuelbar.craft");
        File.WriteAllText(craftPath, Craft);
        return DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres,
            bodiesConfigText: BodyText,
            spawnOnPad: false,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: PartCatalogue.FromText(Parts),
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
    }

    [Fact]
    public void Snapshot_fuel_fraction_covers_the_group_the_lit_engine_drops_next()
    {
        var session = CreateSession();
        Assert.Equal(2, session.CurrentStage);

        session.SetControls(session.CurrentControls with { Throttle = 0, StageRequested = true });
        session.Step(0.02);
        session.SetControls(session.CurrentControls with { StageRequested = false });

        var snapshot = session.BuildFlightHudSnapshot();
        Assert.NotNull(snapshot);
        var s = snapshot.Value;
        Assert.Equal(0.5, s.CurrentStageFuelFraction, precision: 3);

        var row = Assert.Single(s.StageStack!, r => r.EngineCount > 0);
        Assert.Equal(0.5, row.FuelFraction, precision: 3);
        Assert.Equal(0.75, row.FeedFuelFraction, precision: 3);
    }

    /// <summary>
    /// Plan 1540: the bar follows the Δv readout. When the tank group that drops next is empty the fuel share reads 0 (the staging cue) while the engine still has the
    /// other tank and the Δv text still shows a number; the bar (<c>DeltaVFraction</c>) must then be the Δv left over the Δv the stage started with, never 0.
    /// </summary>
    [Fact]
    public void Bar_tracks_the_stage_delta_v_and_does_not_read_empty_while_delta_v_is_left()
    {
        var session = CreateSession();
        session.SetControls(session.CurrentControls with { Throttle = 1, StageRequested = true });
        session.Step(0.02);
        session.SetControls(session.CurrentControls with { StageRequested = false });

        var first = Assert.Single(session.BuildFlightHudSnapshot()!.Value.StageStack!, r => r.EngineCount > 0);
        Assert.NotNull(first.DeltaVFraction);
        Assert.True(first.DeltaVMetresPerSecond > 0);
        Assert.Equal(1.0, first.DeltaVFraction!.Value, precision: 3);

        var previous = 1.0;
        var sawDropGroupEmpty = false;
        for (var i = 0; i < 600; i++)
        {
            session.Step(0.05);
            var row = Assert.Single(session.BuildFlightHudSnapshot()!.Value.StageStack!, r => r.EngineCount > 0);
            var fraction = row.DeltaVFraction!.Value;
            Assert.True(fraction <= previous + 1e-9, $"the bar rose from {previous} to {fraction}");
            Assert.Equal(row.DeltaVMetresPerSecond / first.DeltaVMetresPerSecond, fraction, precision: 3);
            previous = fraction;
            if (row.FuelFraction < 1e-9 && row.DeltaVMetresPerSecond > 1.0)
            {
                sawDropGroupEmpty = true;
                Assert.True(fraction > 0.01, $"bar {fraction} reads empty with {row.DeltaVMetresPerSecond:F1} m/s left");
                break;
            }
        }
        Assert.True(sawDropGroupEmpty, "the drop group never emptied while the stage still had Δv");
    }
}
