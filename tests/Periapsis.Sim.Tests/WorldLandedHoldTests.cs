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

/// <summary>
/// Plan 064: a non-primary vessel left on the ground by an impact is held at a body-fixed point
/// instead of falling through the surface on rails.
/// </summary>
public class WorldLandedHoldTests
{
    private static readonly BodyRecord Body =
        new(2, 3.5316e12, 8.4e7, null, 600_000, RotationPeriod: 21_549.425);

    private static SimWorld MakeWorldWithVessel()
    {
        var world = new SimWorld(new[] { Body }, new Dictionary<int, Vec3> { [2] = Vec3.Zero });
        var elements = new OrbitalElements(700_000, 0, 0, 0, 0, 0, 0, 2);
        world.AddVessel(new RailsVessel(2, elements, 0, "Debris"), new ResourceInventory(500));
        return world;
    }

    [Fact]
    public void HeldVessel_StaysAtItsBodyFixedPoint_AcrossRailsSteps()
    {
        var world = MakeWorldWithVessel();
        var surfacePoint = new Vec3(0.6, 0.8, 0.0) * 600_010;
        world.SetLandedBodyFixed(0, surfacePoint);

        world.AdvanceRails(5_000, 10);

        var v = world.Vessels[0];
        var inertial = v.Vessel.RelativeState(Body.Mu).Position;
        var bodyFixed = BodyFixedFrame.FromInertial(inertial, Body.RotationAngleAt(v.Vessel.UniversalTime));
        Assert.True((bodyFixed - surfacePoint).Magnitude < 0.01,
            $"held vessel drifted {(bodyFixed - surfacePoint).Magnitude:F3} m");
        Assert.Equal("LANDED", v.Sit);
    }

    [Fact]
    public void HeldVessel_SurvivesSaveAndLoad()
    {
        var world = MakeWorldWithVessel();
        var surfacePoint = new Vec3(0.0, 0.6, 0.8) * 600_010;
        world.SetLandedBodyFixed(0, surfacePoint);
        world.AdvanceRails(100, 10);

        var loaded = SimWorld.FromFlightSave(world.ToFlightSaveText(), new[] { Body });
        Assert.True(loaded.Vessels[0].LandedBodyFixed is Vec3 held && (held - surfacePoint).Magnitude < 0.5,
            "loaded vessel lost its surface hold");

        loaded.AdvanceRails(3_000, 10);
        var v = loaded.Vessels[0];
        var bodyFixed = BodyFixedFrame.FromInertial(
            v.Vessel.RelativeState(Body.Mu).Position, Body.RotationAngleAt(v.Vessel.UniversalTime));
        Assert.True((bodyFixed - surfacePoint).Magnitude < 0.5);
    }
}
