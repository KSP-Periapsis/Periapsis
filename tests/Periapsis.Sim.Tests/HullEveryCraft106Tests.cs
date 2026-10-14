// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 106: a craft with no wheel or leg part rests on its hull. Session fixtures through
/// <see cref="DemoFreePlaySession"/>, as <see cref="HullContact105Tests"/> does for a craft with one leg.
/// </summary>
public sealed class HullEveryCraft106Tests
{
    private const double SessionRadius = 600_000.0;

    private readonly ITestOutputHelper _out;

    public HullEveryCraft106Tests(ITestOutputHelper output) => _out = output;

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

    // A capsule-like craft: a pod (2.5 x 1 x 2.5 m box, inline drag cube) on a thin wide heat shield. No legs.
    private const string Parts = """

        PART
        {
            name = cap.pod
            title = Cap Pod
            category = Pods
            mass = 0.8
            DRAG_CUBE
            {
                cube = Default, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 0,0,0, 1.25,1,1.25
            }
        }

        PART
        {
            name = cap.shield
            title = Cap Shield
            category = Utility
            mass = 0.1
            DRAG_CUBE
            {
                cube = Default, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 0,0,0, 1.25,0.3,1.25
            }
        }
        """;

    private const string Craft = """
        ship = Capsule Toy
        version = periapsis-test
        type = VAB
        description = Synthetic capsule with no legs for plan 106 (not stock).

        PART
        {
            part = cap.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = cap.shield_2
        }

        PART
        {
            part = cap.shield_2
            pos = 0,-0.65,0
            rot = 0,0,0,1
            link = cap.pod_1
        }
        """;

    private static DemoFreePlaySession Create(bool spawnOnPad)
    {
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText + Parts);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-hull106-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "capsule.craft");
        File.WriteAllText(craftPath, Craft);

        return DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres,
            bodiesConfigText: BodyText,
            spawnOnPad: spawnOnPad,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
    }

    [Fact]
    public void Session_a_legless_capsule_landed_tilted_rests_on_its_hull_not_crashed()
    {
        var session = Create(spawnOnPad: false);

        // The CoM sits near the pod; the lowest hull corner is about 0.85 m below it at a 20 degree tilt. Start 5 cm
        // above that so the touchdown is gentle. Vessel nose (body +Z) is the stack axis; turning it to the radial
        // (+X) takes a quarter turn about Y, then the tilt is a 20 degree turn about the world Z axis.
        var tilt = Quat.FromAxisAngle(Vec3.UnitZ, 20.0 * System.Math.PI / 180.0) * Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2);
        var position = new Vec3(SessionRadius + 0.9, 0, 0);
        var velocity = BodyFixedFrame.SurfaceVelocity(position, 21600);
        var mass = session.PrimaryInventory?.TotalMassKg ?? 1.0;
        session.SetPrimaryPhysics(new PhysicsState(2, position, velocity, session.UniversalTime, mass));
        session.SetPrimaryAttitude(tilt);

        var minAltitude = double.MaxValue;
        for (var i = 0; i < 20 * 50; i++)
        {
            session.Step(0.02, 1.0);
            if (session.TryPrimaryPhys(out var p, out _))
                minAltitude = System.Math.Min(minAltitude, p.Position.Magnitude - SessionRadius);
        }

        session.TryPrimaryPhys(out var phys, out var body);
        var altitude = phys.Position.Magnitude - SessionRadius;
        var groundSpeed = (phys.Velocity - BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod)).Magnitude;
        var noseUp = Vec3.Dot(session.EffectiveAttitude.Rotate(Vec3.UnitZ), phys.Position.Normalized);
        var tiltDeg = System.Math.Acos(System.Math.Clamp(noseUp, -1, 1)) * 180 / System.Math.PI;
        _out.WriteLine(
            $"hull points {session.HullPointCount}; elements {session.ContactReadouts.Count}; CoM altitude {altitude:F3} m (min {minAltitude:F3}); " +
            $"tilt {tiltDeg:F2} deg; ground speed {groundSpeed * 1000:F3} mm/s; landed {session.IsLanded}; crashed {session.IsCrashed}; " +
            $"decision {session.LastContactDecision}");

        Assert.True(session.IsGroundContactVessel);
        Assert.Empty(session.ContactReadouts);
        Assert.False(session.IsDrivable);
        Assert.True(session.HullPointCount >= 8);
        Assert.False(session.IsCrashed);
        Assert.True(session.IsLanded);
        Assert.StartsWith("contact path", session.LastContactDecision);
        Assert.True(groundSpeed < 0.01, $"still moving at {groundSpeed} m/s");
        // On its base the CoM is about 0.7 m up; on its side about 0.7 as well. Sunk through the ground it would be near 0.
        Assert.InRange(altitude, 0.4, 1.0);
        Assert.True(minAltitude > 0.3, $"sank to {minAltitude} m");
        // It is no longer stuck at the 20 degrees it landed at: upright, or on its side.
        Assert.True(tiltDeg < 5.0 || System.Math.Abs(tiltDeg - 90.0) < 10.0, $"rests at {tiltDeg} deg");
    }

    [Fact]
    public void Session_a_legless_craft_on_the_pad_deck_stands_still_for_ten_seconds()
    {
        var session = Create(spawnOnPad: true);

        for (var i = 0; i < 5; i++)
            session.Step(0.02, 1.0);
        session.TryPrimaryPhys(out var start, out var body);
        var startBodyFixed = BodyFixedFrame.FromInertial(start.Position, body.RotationAngleAt(start.UniversalTime));
        var maxMove = 0.0;
        for (var i = 0; i < 10 * 50; i++)
        {
            session.Step(0.02, 1.0);
            session.TryPrimaryPhys(out var p, out _);
            var now = BodyFixedFrame.FromInertial(p.Position, body.RotationAngleAt(p.UniversalTime));
            maxMove = System.Math.Max(maxMove, (now - startBodyFixed).Magnitude);
        }

        var noseUp = Vec3.Dot(session.EffectiveAttitude.Rotate(Vec3.UnitZ), session.TryPrimaryPhys(out var end, out _) ? end.Position.Normalized : Vec3.UnitX);
        var tiltDeg = System.Math.Acos(System.Math.Clamp(noseUp, -1, 1)) * 180 / System.Math.PI;
        _out.WriteLine(
            $"hull points {session.HullPointCount}; moved {maxMove:F4} m; tilt {tiltDeg:F3} deg; landed {session.IsLanded}; " +
            $"crashed {session.IsCrashed}; decision {session.LastContactDecision}");

        Assert.True(session.IsGroundContactVessel);
        Assert.False(session.IsCrashed);
        Assert.True(maxMove < 0.05, $"moved {maxMove} m");
        Assert.True(tiltDeg < 1.0, $"tilted {tiltDeg} deg");
    }
}
