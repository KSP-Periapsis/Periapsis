// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 090: the two boosters of a pair leave a pad-spawned core as mirror images. A piece that has just
/// separated is inside the core's bounding sphere, and the sphere push-out used to teleport it metres in
/// the first step, unevenly. Synthetic craft with stock densities (AGENTS.md "Writing a flight test").
/// </summary>
public class SeparatingPieces090Tests
{
    private const double EjectionForceKgfSeconds = 200.0;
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
                ejectionForce = 200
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

    // A pod with a core tank, and a booster tank each side on its own radial decoupler, mirrored about x = 0 and
    // raised well above the pad, so the pieces are in the air after the split instead of resting on the deck.
    private const string Craft = """
        ship = Mirror Boosters
        version = periapsis-test
        type = VAB

        PART
        {
            part = test.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = test.tank_2
            link = test.decoupler_3
            link = test.decoupler_5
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
            pos = 0.8,0.6,0
            rot = 0,0,0,1
            link = test.tank_4
            istg = 1
        }
        PART
        {
            part = test.tank_4
            pos = 1.6,0.6,0
            rot = 0,0,0,1
            istg = 1
        }
        PART
        {
            part = test.decoupler_5
            pos = -0.8,0.6,0
            rot = 0,0,0,1
            link = test.tank_6
            istg = 1
        }
        PART
        {
            part = test.tank_6
            pos = -1.6,0.6,0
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
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-090-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "boosters.craft");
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

        // The spawn record is not the pad state until the session has stepped once and committed it.
        for (var i = 0; i < 10; i++)
            session.Step(StepSeconds);
        return session;
    }

    private static void Stage(DemoFreePlaySession session)
    {
        session.SetControls(session.CurrentControls with { Throttle = 0, StageRequested = true });
        session.Step(StepSeconds);
        session.SetControls(session.CurrentControls with { StageRequested = false });
    }

    /// <summary>
    /// Position and velocity of vessel <paramref name="index"/> relative to the primary (the core), both read from the
    /// world records at the same epoch. (A pad-held primary's physics state is not advanced, so it is not used.)
    /// </summary>
    private static (Vec3 Position, Vec3 Velocity) RelativeToCore(DemoFreePlaySession session, int index)
    {
        Assert.True(session.TryPrimaryPhys(out _, out var body));
        var core = session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel.RelativeState(body.Mu);
        var state = session.World.Vessels[index].Vessel.RelativeState(body.Mu);
        return (state.Position - core.Position, state.Velocity - core.Velocity);
    }

    private static int IndexOfPart(DemoFreePlaySession session, string partId)
    {
        for (var i = 0; i < session.World.Vessels.Count; i++)
        {
            var parts = session.World.Vessels[i].AssemblyParts;
            if (parts is not null && parts.Count > 0 && parts[0].PartInstanceId == partId)
                return i;
        }

        throw new InvalidOperationException("no vessel starts with " + partId);
    }

    private static double ExpectedEjectionSpeed(DemoFreePlaySession session, int index) =>
        EjectionForceKgfSeconds * 9.80665 / session.World.Vessels[index].Inventory!.TotalMassKg;

    [Fact]
    public void Booster_pair_leaves_symmetrically_without_a_teleport()
    {
        var session = CreatePadSession();
        Stage(session);
        Assert.Equal(3, session.World.Vessels.Count);
        var left = IndexOfPart(session, "test.decoupler_5");
        var right = IndexOfPart(session, "test.decoupler_3");

        // The fixture must exercise the path: both pieces sit inside the core's bounding sphere at the split.
        var coreRadius = VesselActivationRanges.CollisionRadius(
            session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts);
        foreach (var i in new[] { left, right })
        {
            var pieceRadius = VesselActivationRanges.CollisionRadius(session.World.Vessels[i].AssemblyParts);
            var gap = RelativeToCore(session, i).Position.Magnitude;
            Assert.True(gap < coreRadius + pieceRadius, $"piece {i} at {gap:F3} m, radii {coreRadius:F3} + {pieceRadius:F3}");
        }

        Assert.Equal(2, session.SeparatingPieceCount);
        Assert.True(session.IsSeparating(left));
        Assert.True(session.IsSeparating(right));

        // Right after the split each piece moves away from the core at the ejection impulse over its mass.
        foreach (var i in new[] { left, right })
        {
            var (position, velocity) = RelativeToCore(session, i);
            var expected = ExpectedEjectionSpeed(session, i);
            var away = Vec3.Dot(velocity, position.Normalized);
            Assert.True(System.Math.Abs(away - expected) < 0.05 * expected,
                $"piece {i}: speed away from the core {away:F3} m/s, expected {expected:F3}");
        }

        // One more step moves each piece by about its speed times the step, not by metres.
        var before = new Dictionary<int, Vec3>();
        foreach (var i in new[] { left, right })
            before[i] = RelativeToCore(session, i).Position;
        session.Step(StepSeconds);
        foreach (var i in new[] { left, right })
        {
            var moved = (RelativeToCore(session, i).Position - before[i]).Magnitude;
            Assert.True(moved <= ExpectedEjectionSpeed(session, i) * 1.05 * StepSeconds + 0.01,
                $"piece {i} moved {moved:F3} m in one step");
        }

        for (var n = 0; n < (int)System.Math.Round(3.0 / StepSeconds); n++)
            session.Step(StepSeconds);

        var dl = RelativeToCore(session, IndexOfPart(session, "test.decoupler_5")).Position.Magnitude;
        var dr = RelativeToCore(session, IndexOfPart(session, "test.decoupler_3")).Position.Magnitude;
        Assert.True(System.Math.Abs(dl - dr) < 0.01 * System.Math.Max(dl, dr),
            $"distances from the core differ: {dl:F3} m and {dr:F3} m");
    }

    [Fact]
    public void Exemption_ends_once_separated_and_a_piece_pushed_back_collides()
    {
        var session = CreatePadSession();
        Stage(session);
        Assert.Equal(2, session.SeparatingPieceCount);

        for (var n = 0; n < 150 && session.SeparatingPieceCount > 0; n++)
            session.Step(StepSeconds);
        Assert.Equal(0, session.SeparatingPieceCount);

        // Put one booster back inside the core's sphere: it is an ordinary piece now and is pushed out again.
        var index = IndexOfPart(session, "test.decoupler_3");
        Assert.True(session.TryPrimaryPhys(out var core, out var body));
        // A purely radial state has no orbit plane (ToRails throws), so add a small sideways drift.
        var drift = Vec3.Cross(core.Position, Vec3.UnitZ).Normalized * 0.5;
        var pushed = new PhysicsState(body.Id, core.Position + new Vec3(0.3, 0.0, 0.0), core.Velocity + drift,
            core.UniversalTime, session.World.Vessels[index].Inventory!.TotalMassKg);
        session.World.ReplaceVessel(index, pushed.ToRails(body.Mu, session.World.Vessels[index].Vessel.Name));
        Assert.False(session.IsSeparating(index));

        session.Step(StepSeconds);
        index = IndexOfPart(session, "test.decoupler_3");
        var coreRadius = VesselActivationRanges.CollisionRadius(
            session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts);
        var pieceRadius = VesselActivationRanges.CollisionRadius(session.World.Vessels[index].AssemblyParts);
        var distance = RelativeToCore(session, index).Position.Magnitude;
        Assert.True(distance > 0.9 * (coreRadius + pieceRadius),
            $"piece left {distance:F3} m from the core, spheres touch at {coreRadius + pieceRadius:F3} m");
    }
}
