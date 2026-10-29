// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Collision;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 263: the facility contact probe on the engine-free world. Each test builds a small world around the session's craft from the
/// craft's own measured geometry, and the expected numbers are the geometry's (slab top radius, wall penetration), not the probe's.
/// </summary>
public class FacilityContactProbe263Tests
{
    private static (DemoFreePlaySession Session, Vec3 Position, Vec3 Up, Quat Attitude, double Theta) Setup()
    {
        var session = RoofWheels115Tests.CreateCapsule(0.9);
        session.Step(0.02); // the hull points are built by the first step
        Assert.True(session.TryPrimaryPhys(out var phys, out var body));
        var theta = body.RotationAngleAt(session.UniversalTime);
        var position = BodyFixedFrame.FromInertial(phys.Position, theta);
        var attitude = (Quat.FromAxisAngle(Vec3.UnitZ, -theta) * session.EffectiveAttitude).Normalized;
        return (session, position, position.Normalized, attitude, theta);
    }

    private static (Vec3 U, Vec3 V) Perpendiculars(Vec3 up)
    {
        var seed = System.Math.Abs(up.X) < 0.9 ? Vec3.UnitX : Vec3.UnitY;
        var u = Vec3.Cross(up, seed).Normalized;
        return (u, Vec3.Cross(up, u));
    }

    /// <summary>The lowest rigid sphere's centre depth below the CoM along up, plus its radius and skin: how far the craft reaches down.</summary>
    private static double ReachBelow(DemoFreePlaySession session, Quat attitude, Vec3 up, FacilityContactProbe probe)
    {
        var reach = 0.0;
        foreach (var s in session.GetFacilityCollisionSpheres())
        {
            var c = attitude.Rotate(CraftAssembly.AssemblyToBodyPosition(s.CentreBodyMetres));
            reach = System.Math.Max(reach, -Vec3.Dot(c, up) + s.RadiusMetres + probe.SkinWidthMetres);
        }
        return reach;
    }

    [Fact]
    public void FlatNonGroundSlabUnderTheCraft_IsReportedAsSupportAtItsTopRadius()
    {
        var (session, pos, up, attitude, _) = Setup();
        var (u, v) = Perpendiculars(up);
        var probeless = new FacilityContactProbe(new FacilityCollisionWorld());
        var reach = ReachBelow(session, attitude, up, probeless);
        Assert.True(reach > 0.5, $"the craft reaches {reach} m below its CoM");

        // A slab 3 m under the lowest sphere (inside the 5 m support cast), 1 m thick, 400 m square.
        var topRadius = pos.Magnitude - reach - 3.0;
        var world = new FacilityCollisionWorld();
        world.AddBox("roof", false, 4, "SlabHall", up * (topRadius - 0.5), u, v, up, new Vec3(200, 200, 0.5));
        var probe = new FacilityContactProbe(world);

        var result = probe.Measure(session, 1.0 / 60.0);

        Assert.Null(result.SkipReason);
        Assert.NotNull(result.SupportRadius);
        // The hit point is on the slab's top face, within a few metres of straight below the craft: its radius is the top's to the curvature of 1 m of lateral offset.
        Assert.True(System.Math.Abs(result.SupportRadius!.Value - topRadius) < 0.01, $"support {result.SupportRadius} vs slab top {topRadius}");
    }

    [Fact]
    public void FlatGroundSlabUnderTheCraft_IsNotASupportSurface_ButHullPointsFindIt()
    {
        var (session, pos, up, attitude, _) = Setup();
        var (u, v) = Perpendiculars(up);
        var probeless = new FacilityContactProbe(new FacilityCollisionWorld());
        var reach = ReachBelow(session, attitude, up, probeless);
        var topRadius = pos.Magnitude - reach - 0.5;
        var world = new FacilityCollisionWorld();
        world.AddBox("pad", true, 0, "LaunchPad", up * (topRadius - 0.5), u, v, up, new Vec3(200, 200, 0.5));
        var probe = new FacilityContactProbe(world);

        var result = probe.Measure(session, 1.0 / 60.0);

        Assert.Null(result.SupportRadius); // ground is the surface hold's job
        Assert.Equal("null (path 3)", result.Support);
        Assert.NotNull(result.HullHits);
        var hits = result.HullHits!.Where(h => h is not null).ToList();
        Assert.NotEmpty(hits);
        Assert.All(hits, h => Assert.False(h!.Value.IsRoof));
        Assert.All(hits, h => Assert.True(System.Math.Abs(h!.Value.PointBodyFixed.Magnitude - topRadius) < 0.01));
    }

    [Fact]
    public void HullPointsOnANonGroundSlab_AreClassifiedRoof()
    {
        var (session, pos, up, attitude, _) = Setup();
        Assert.True(session.HullPointsVesselFrame.Count > 0, "the test craft has hull points");
        var (u, v) = Perpendiculars(up);
        // A roof 0.3 m under the lowest hull point.
        var lowest = session.HullPointsVesselFrame.Min(p => Vec3.Dot(attitude.Rotate(p), up));
        var topRadius = pos.Magnitude + lowest - 0.3;
        var world = new FacilityCollisionWorld();
        world.AddBox("roof", false, 4, "Hall", up * (topRadius - 0.5), u, v, up, new Vec3(200, 200, 0.5));
        var probe = new FacilityContactProbe(world);

        var result = probe.Measure(session, 1.0 / 60.0);

        Assert.NotNull(result.HullHits);
        var lowestHit = result.HullHits!.Where(h => h is not null).ToList();
        Assert.NotEmpty(lowestHit);
        Assert.All(lowestHit, h => Assert.True(h!.Value.IsRoof));
    }

    [Fact]
    public void SphereSweptIntoAWall_PushesBackByThePenetration()
    {
        var (session, pos, up, attitude, theta) = Setup();
        var (u, v) = Perpendiculars(up);
        var spheres = session.GetFacilityCollisionSpheres();
        Assert.NotEmpty(spheres);
        var probeless = new FacilityContactProbe(new FacilityCollisionWorld());

        // A wall facing the craft, its near face 0.4 m from the sphere of the first part to meet it after a 1 m move along u.
        // Use the sphere that reaches furthest along u so the wall is the first thing every other sphere would also meet.
        var skin = probeless.SkinWidthMetres;
        double Extent(Quat a, CollisionSphere s) => Vec3.Dot(a.Rotate(CraftAssembly.AssemblyToBodyPosition(s.CentreBodyMetres)), u) + s.RadiusMetres + skin;
        var reach = spheres.Max(s => Extent(attitude, s));
        var face = Vec3.Dot(pos, u) + reach + 0.4;
        var world = new FacilityCollisionWorld();
        world.AddBox("wall", false, 2, "Tower", u * (face + 1.0) + up * Vec3.Dot(pos, up), u, v, up, new Vec3(1.0, 200, 200));
        // Plan 737: this is the bounding-sphere broad phase's depth; the narrow phase (the default) pushes back by the part's real box.
        var probe = new FacilityContactProbe(world) { NarrowPhase = false };

        // Frame 1 seeds the last clear pose; then the craft moves 1.0 m along u, 0.6 m into the wall's face.
        var first = probe.Measure(session, 1.0 / 60.0);
        Assert.Empty(first.Contacts);
        Assert.True(session.TryPrimaryPhys(out var phys, out _));
        var moved = pos + u * 1.0;
        session.SetPrimaryPhysics(phys with { Position = BodyFixedFrame.ToInertial(moved, theta) });

        var second = probe.Measure(session, 1.0 / 60.0);

        Assert.NotEmpty(second.Contacts);
        Assert.Contains("wall", second.SweepHit);
        Assert.Contains("Tower", second.TouchedFacilities);
        // The sphere that reaches furthest along u meets the face first; its depth is 1.0 - 0.4 = 0.6 m. Other spheres reach less, so
        // the deepest push-back of the frame is that one.
        var deepest = second.Contacts.Max(c => c.OverlapDepth);
        Assert.True(System.Math.Abs(deepest - 0.6) < 1e-6, $"push-back {deepest} vs penetration 0.6");
        Assert.All(second.Contacts, c => Assert.True(Vec3.Dot(c.NormalBodyFixed, -u) > 0.999));
    }

    [Fact]
    public void GroundSlabInTheWay_IsNotAnObstacle()
    {
        var (session, pos, up, attitude, theta) = Setup();
        var (u, v) = Perpendiculars(up);
        var world = new FacilityCollisionWorld();
        world.AddBox("wallish-ground", true, 0, "Runway", u * 3.0 + up * Vec3.Dot(pos, up), u, v, up, new Vec3(1.0, 200, 200));
        var probe = new FacilityContactProbe(world);
        probe.Measure(session, 1.0 / 60.0);
        Assert.True(session.TryPrimaryPhys(out var phys, out _));
        session.SetPrimaryPhysics(phys with { Position = BodyFixedFrame.ToInertial(pos + u * 4.0, theta) });

        var result = probe.Measure(session, 1.0 / 60.0);

        Assert.Empty(result.Contacts);
        Assert.Null(result.SweepHit);
    }

    [Fact]
    public void AttachedWorld_RunsTheProbeAfterEachStep_AndMarksTheCollisionReady()
    {
        var session = TestCraftHelper.CreateSession(spawnOnPad: true, bodyId: 2);
        Assert.False(session.FacilityCollisionReady);
        session.AttachFacilityCollision(new FacilityCollisionWorld());
        Assert.True(session.FacilityCollisionReady);
        Assert.Null(session.LastFacilityProbeResult);

        session.Step(1.0 / 60.0);

        Assert.NotNull(session.LastFacilityProbeResult);
        Assert.Null(session.LastFacilityProbeResult!.SkipReason);
    }
}
