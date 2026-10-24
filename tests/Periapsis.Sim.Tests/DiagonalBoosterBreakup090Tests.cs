// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 090 follow-up: two boosters on a diagonal, point-symmetric about the core, land on the pad deck and
/// break apart. The pieces they break into must stay point-symmetric, tank end outboard of the decoupler.
/// Before the fix the pieces were stamped with the world epoch while their state was at the later epoch of the
/// unpacked vessel, so both slid by the surface speed times the gap in the same direction: out for one booster,
/// in for the other.
/// </summary>
public class DiagonalBoosterBreakup090Tests
{
    private const double StepSeconds = 0.02;

    // A rotating body: on a non-rotating one a pad-held craft is radial, and its world record falls back to
    // circular-orbit bookkeeping, which a split would hand to the pieces as velocity.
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
            DRAG_CUBE
            {
                cube = Default, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 0,0,0, 0.8,0.8,0.8
            }
        }
        PART
        {
            name = test.decoupler
            title = Test Decoupler
            category = Coupling
            mass = 0.05
            crashTolerance = 50
            DRAG_CUBE
            {
                cube = Default, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 0,0,0, 0.8,0.8,0.8
            }
            MODULE
            {
                name = ModuleDecouple
                ejectionForce = 0 // plan 608: a push at the decoupler now spins the booster, which then lands on its nose; this fixture is about where the pieces break, so it drops straight
            }
        }
        PART
        {
            name = test.nose
            title = Test Nose
            category = Aero
            mass = 0.05
            crashTolerance = 50
            DRAG_CUBE
            {
                cube = Default, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 0,0,0, 0.8,0.8,0.8
            }
        }
        PART
        {
            name = test.tank
            title = Test Tank
            category = FuelTank
            mass = 0.1
            crashTolerance = 0.5
            DRAG_CUBE
            {
                cube = Default, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 0,0,0, 0.8,0.8,0.8
            }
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

    // A pod and core tank, and on each side a booster of three parts (decoupler, tank, nose) on the DIAGONAL, as in
    // a stock craft: the two boosters are point-symmetric about the core axis, not mirrored across the x axis.
    // The tank hangs lowest and is the weak part, so a landing destroys it and leaves the decoupler and the nose apart.
    private const string Craft = """
        ship = Diagonal Boosters
        version = periapsis-test
        type = VAB

        PART
        {
            part = test.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = test.tank_2
            link = test.decoupler_3
            link = test.decoupler_6
        }
        PART
        {
            part = test.tank_2
            pos = 0,-1,0
            rot = 0,0,0,1
        }
        PART
        {
            part = test.decoupler_3
            pos = 1.061,2.0,-0.613
            rot = 0,0,0,1
            link = test.tank_4
            istg = 1
        }
        PART
        {
            part = test.tank_4
            pos = 1.744,1.4,-1.007
            rot = 0,0,0,1
            link = test.nose_5
            istg = 1
        }
        PART
        {
            part = test.nose_5
            pos = 2.4,2.0,-1.386
            rot = 0,0,0,1
            istg = 1
        }
        PART
        {
            part = test.decoupler_6
            pos = -1.061,2.0,0.613
            rot = 0,0,0,1
            link = test.tank_7
            istg = 1
        }
        PART
        {
            part = test.tank_7
            pos = -1.744,1.4,1.007
            rot = 0,0,0,1
            link = test.nose_8
            istg = 1
        }
        PART
        {
            part = test.nose_8
            pos = -2.4,2.0,1.386
            rot = 0,0,0,1
            istg = 1
        }
        """;

    private static DemoFreePlaySession CreatePadSession()
    {
        var catalogue = PartCatalogue.FromText(Parts);
        var densities = new Dictionary<string, double>
        {
            ["LiquidFuel"] = 5.0,
            ["Oxidizer"] = 5.0,
            ["ElectricCharge"] = 0.0,
        };
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-090b-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "diagonal.craft");
        File.WriteAllText(craftPath, Craft);
        var session = DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres,
            bodiesConfigText: BodyText,
            spawnOnPad: true,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        // The spawn record is not the pad state until the session has stepped and committed it.
        for (var i = 0; i < 10; i++)
            session.Step(StepSeconds);
        return session;
    }

    /// <summary>
    /// Horizontal offset, in the body-fixed frame, from the pad centre of the held vessel whose first part is
    /// <paramref name="partId"/>; null while it is not held.
    /// </summary>
    private static Vec3? HorizontalOffsetFromPad(DemoFreePlaySession session, string partId)
    {
        for (var i = 1; i < session.World.Vessels.Count; i++)
        {
            var parts = session.World.Vessels[i].AssemblyParts;
            if (parts is not { Count: > 0 } || parts[0].PartInstanceId != partId)
                continue;
            if (session.World.Vessels[i].LandedBodyFixed is not Vec3 fixedPos)
                return null;
            var pad = session.PadBodyFixedPosition;
            var up = pad.Normalized;
            var delta = fixedPos - pad;
            return delta - up * Vec3.Dot(delta, up);
        }

        return null;
    }

    [Fact]
    public void Boosters_that_break_on_landing_stay_point_symmetric_with_the_tank_outboard()
    {
        var session = CreatePadSession();
        session.SetControls(session.CurrentControls with { Throttle = 0, StageRequested = true });
        session.Step(StepSeconds);
        session.SetControls(session.CurrentControls with { StageRequested = false });

        Vec3? decouplerA = null, decouplerB = null, noseA = null, noseB = null;
        for (var n = 0; n < 400; n++)
        {
            session.Step(StepSeconds);
            decouplerA = HorizontalOffsetFromPad(session, "test.decoupler_3");
            decouplerB = HorizontalOffsetFromPad(session, "test.decoupler_6");
            noseA = HorizontalOffsetFromPad(session, "test.nose_5");
            noseB = HorizontalOffsetFromPad(session, "test.nose_8");
            if (decouplerA.HasValue && decouplerB.HasValue && noseA.HasValue && noseB.HasValue)
                break;
        }

        // The landing must have broken each booster in two (a decoupler piece and a nose piece apiece).
        Assert.True(decouplerA.HasValue && decouplerB.HasValue && noseA.HasValue && noseB.HasValue,
            "each booster should land and break into a decoupler piece and a nose piece");

        // Point symmetry about the core: A's piece sits opposite B's counterpart.
        Assert.True((decouplerA!.Value + decouplerB!.Value).Magnitude < 0.05,
            $"decouplers not opposite: {decouplerA.Value} and {decouplerB.Value}");
        Assert.True((noseA!.Value + noseB!.Value).Magnitude < 0.05,
            $"noses not opposite: {noseA.Value} and {noseB.Value}");

        // The tank end stays outboard of its decoupler, on both boosters.
        Assert.True(noseA.Value.Magnitude > decouplerA.Value.Magnitude,
            $"booster A: nose at {noseA.Value.Magnitude:F2} m, decoupler at {decouplerA.Value.Magnitude:F2} m");
        Assert.True(noseB.Value.Magnitude > decouplerB.Value.Magnitude,
            $"booster B: nose at {noseB.Value.Magnitude:F2} m, decoupler at {decouplerB.Value.Magnitude:F2} m");
    }
}
