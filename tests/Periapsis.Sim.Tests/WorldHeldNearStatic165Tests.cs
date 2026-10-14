// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Vessel;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 165: a held vessel stays at its body-fixed point on a body that barely (or never) turns.</summary>
public class WorldHeldNearStatic165Tests
{
    public static IEnumerable<object?[]> Rotations()
    {
        yield return new object?[] { null };
        yield return new object?[] { 1.0e12 };
        yield return new object?[] { 138_984.0 };
        yield return new object?[] { 21_549.425 };
    }

    private static (SimWorld World, BodyRecord Body) Make(double? rotation)
    {
        var body = new BodyRecord(2, 6.51e10, 1.3e6, null, 200_000, RotationPeriod: rotation);
        var world = new SimWorld(new[] { body }, new Dictionary<int, Vec3> { [2] = Vec3.Zero });
        // A stale circular record well above the surface: Kepler propagation of it would carry the vessel away.
        world.AddVessel(new RailsVessel(2, new OrbitalElements(203_050, 0, 0, 0, 0, 0, 0, 2), 0, "Held"), new ResourceInventory(500));
        world.AddVessel(new RailsVessel(2, new OrbitalElements(300_000, 0, 0, 0, 0, 0, 0, 2), 0, "Other"), new ResourceInventory(500));
        return (world, body);
    }

    private static double Drift(SimWorld world, BodyRecord body, Vec3 point)
    {
        var v = world.Vessels[0].Vessel;
        var fixedNow = BodyFixedFrame.FromInertial(v.RelativeState(body.Mu).Position, body.RotationAngleAt(v.UniversalTime));
        return (fixedNow - point).Magnitude;
    }

    [Theory]
    [MemberData(nameof(Rotations))]
    public void Held_vessel_stays_put_alone(double? rotation)
    {
        var (world, body) = Make(rotation);
        var point = new Vec3(0.6, 0.8, 0.0) * 200_002;
        world.SetLandedBodyFixed(0, point);
        for (var i = 0; i < 60; i++)
            world.AdvanceRails(10, 10);
        Assert.True(Drift(world, body, point) < 0.1, $"drifted {Drift(world, body, point):F3} m");
    }

    [Theory]
    [MemberData(nameof(Rotations))]
    public void Held_vessel_stays_put_while_another_is_primary(double? rotation)
    {
        var (world, body) = Make(rotation);
        var point = new Vec3(0.6, 0.8, 0.0) * 200_002;
        world.SetLandedBodyFixed(0, point);
        for (var i = 0; i < 60; i++)
            world.AdvanceRailsExcept(1, 10, 10);
        Assert.True(Drift(world, body, point) < 0.1, $"drifted {Drift(world, body, point):F3} m");
    }
}
