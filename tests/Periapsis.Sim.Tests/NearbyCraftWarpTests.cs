// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1020: a craft near the controlled vessel (a person outside, a docking approach) stays in the render frame, at the place the rails
/// prediction gives, during rails time warp. Expected distances are the separation before the warp: two things at rest on the same turning
/// ground keep their separation, and two craft on one orbit keep theirs to first order.
/// </summary>
public class NearbyCraftWarpTests
{
    private const double Radius = 600_000.0;
    private const double RotationPeriod = 21600.0;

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

    private const string PodPart = """

        PART
        {
            name = test.pod
            title = Test Pod
            category = Pods
            mass = 0.8
            CrewCapacity = 1
        }
        """;

    private const string CraftText = """
        ship = Test Pod
        version = periapsis-test
        type = VAB
        description = One-seat pod (not stock), for plan 1020.

        PART
        {
            part = test.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
        }
        """;

    private static DemoFreePlaySession CreateOutside()
    {
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText + PodPart);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-nearwarp-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "pod.craft");
        File.WriteAllText(craftPath, CraftText);
        var session = DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres,
            bodiesConfigText: BodyText,
            spawnOnPad: false,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        var position = new Vec3(Radius + 1.5, 0, 0);
        session.SetPrimaryPhysics(new PhysicsState(2, position, BodyFixedFrame.SurfaceVelocity(position, RotationPeriod),
            session.UniversalTime, session.PrimaryInventory?.TotalMassKg ?? 800));
        session.SetPrimaryAttitude(Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2));
        for (var i = 0; i < 150; i++)
            session.Step(0.02);
        var name = session.PrimaryCrew.Values.Single().Single();
        Assert.Null(session.GoEva(name));
        for (var i = 0; i < 100; i++)
            session.Step(0.02);
        return session;
    }

    /// <summary>The pod in a circular orbit 100 km up, its crew member outside and drifting beside it; the two are in the nearby bubble.</summary>
    private static DemoFreePlaySession CreateOrbitOutside()
    {
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText + PodPart);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-nearwarp-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "pod.craft");
        File.WriteAllText(craftPath, CraftText);
        var session = DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres,
            bodiesConfigText: BodyText,
            spawnOnPad: false,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        var r = Radius + 100_000.0;
        var speed = System.Math.Sqrt(3.5316e12 / r);
        session.SetPrimaryPhysics(new PhysicsState(2, new Vec3(r, 0, 0), new Vec3(0, speed, 0),
            session.UniversalTime, session.PrimaryInventory?.TotalMassKg ?? 800));
        for (var i = 0; i < 50; i++)
            session.Step(0.02);
        var name = session.PrimaryCrew.Values.Single().Single();
        Assert.Null(session.GoEva(name));
        for (var i = 0; i < 100; i++)
            session.Step(0.02);
        return session;
    }

    [Theory]
    [InlineData(10.0)]
    [InlineData(100.0)]
    public void PersonInOrbit_KeepsTheCraftBesideThem_DuringRailsWarp(double rate)
    {
        var session = CreateOrbitOutside();
        var before = Separation(session, out var frame0);
        Assert.InRange(before, 0.5, 100.0);
        // Rails prediction: the relative state of the two at the start, carried straight on (first order: the two share one orbit).
        var craft = 1;
        var mu = 3.5316e12;
        var elementsA = session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel.Elements;
        var elementsB = session.World.Vessels[craft].Vessel.Elements;
        var t0 = session.UniversalTime;
        for (var i = 0; i < 100; i++)
        {
            session.Step(0.02 * rate, warpRate: rate);
            var now = Separation(session, out var frame);
            var t = session.UniversalTime - t0;
            var expected = (TwoBody.PropagateOnRails(mu, elementsB, t0 + t).Position - TwoBody.PropagateOnRails(mu, elementsA, t0 + t).Position).Magnitude;
            Assert.True(System.Math.Abs(now - expected) <= 0.01 * expected + 0.2,
                $"step {i} at {rate}x: separation {now:F3} m, expected {expected:F3} m; {Trace}");
        }
    }

    [Theory]
    [InlineData(10.0)]
    [InlineData(100.0)]
    public void PersonOnALadder_StaysOnTheLandedCraft_DuringRailsWarp(double rate)
    {
        var session = CreateOutside();
        session.LaddersByPartName = new Dictionary<string, PartLadders>(StringComparer.Ordinal)
        {
            ["test_pod"] = new PartLadders("test_pod", new[]
            {
                new LadderBoxSpec("Ladder", LadderShape.Box, new LadderVector(-1, 0, 0), new LadderVector(0, 0, 1), new LadderVector(-1, 0, 0),
                    new LadderVector(0, 1, 0), 1.0, 0.15, 0.15, false),
            }),
        };
        Assert.Null(session.PlaceEvaNearLadder(standOffMetres: 0.4));
        Assert.Null(session.GrabLadder());
        Assert.True(session.EvaHeld);
        for (var i = 0; i < 20; i++)
            session.Step(0.02);
        var before = Separation(session, out _);
        Assert.InRange(before, 0.1, 5.0);
        for (var i = 0; i < 100; i++)
        {
            session.Step(0.02 * rate, warpRate: rate);
            var now = Separation(session, out var frame);
            Assert.True(session.EvaHeld, $"step {i} at {rate}x: the person let go; {Trace}");
            Assert.True(System.Math.Abs(now - before) <= 0.01 * before + 0.05,
                $"step {i} at {rate}x: separation {now:F3} m, was {before:F3} m; {Trace}");
        }
    }

    private static string Trace = "";

    private static double Separation(DemoFreePlaySession session, out RenderFrameSnapshot frame)
    {
        frame = SimPresentationAdapter.Capture(session.World, primaryVesselIndex: DemoFreePlaySession.PrimaryVesselIndex);
        var craft = -1;
        for (var i = 1; i < session.World.Vessels.Count; i++)
            if (session.World.Vessels[i].Kind == VesselKind.Craft)
                craft = i;
        Assert.True(craft > 0, "the craft is not in the world");
        Assert.True(craft < frame.Vessels.Count, "the craft is not in the frame");
        var f = frame;
        Trace = string.Join("; ", Enumerable.Range(0, session.World.Vessels.Count).Select(i => $"{i}:{session.World.Vessels[i].Kind}:{session.World.Vessels[i].Vessel.Name}:{(i < f.Vessels.Count ? f.Vessels[i].CameraLocalPositionExact.Magnitude : -1):F1}:landed={session.World.Vessels[i].LandedBodyFixed.HasValue}"));
        return frame.Vessels[craft].CameraLocalPositionExact.Magnitude;
    }

    [Theory]
    [InlineData(10.0)]
    [InlineData(100.0)]
    public void PersonOutside_KeepsTheLandedCraftWhereItIs_DuringRailsWarp(double rate)
    {
        var session = CreateOutside();
        var before = Separation(session, out _);
        Assert.InRange(before, 0.5, 100.0);
        for (var i = 0; i < 100; i++)
        {
            session.Step(0.02 * rate, warpRate: rate);
            var now = Separation(session, out var frame);
            Assert.True(System.Math.Abs(now - before) <= 0.01 * before + 0.15,
                $"step {i} at {rate}x: separation {now:F3} m, was {before:F3} m, UT {frame.UniversalTime:F1}; {Trace}");
        }
    }
}
