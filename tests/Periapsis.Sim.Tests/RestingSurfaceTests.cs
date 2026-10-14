// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// The resting-surface rule (plan 044): the surface hold holds a craft at the greater of the
/// terrain contact radius and whatever raised surface the probe's support query reports.
///
/// <para>Plan 044 changed the resting surface from a touchdown event (042b) to a per-frame support
/// query. The tests below exercise the new seam: <see cref="DemoFreePlaySession.ReportSupportingSurface"/>
/// sets the surface directly, and the absence of a report (probe not running) preserves it.</para>
/// </summary>
public class RestingSurfaceTests
{
    private const double SlabHeightMetres = 20.0;

    private static DemoFreePlaySession OnRelocatedPad()
    {
        var session = TestCraftHelper.CreateSession(spawnOnPad: true, bodyId: 2);
        var pad = session.PadBodyFixedPosition;
        session.RelocatePad(pad.Normalized * (pad.Magnitude + SlabHeightMetres));
        session.RepinPrimaryToPad();
        return session;
    }

    [Fact]
    public void PadContactRadiusIsExactlyTheDeckPlane()
    {
        var session = OnRelocatedPad();

        Assert.True(session.TryGetPrimaryContactRadius(out var contact));

        Assert.Equal(session.PadRestBodyFixedPosition.Magnitude, contact, 9);
    }

    [Fact]
    public void PadOnDeckRecordsNoFacilitySurface()
    {
        var session = OnRelocatedPad();

        Assert.Equal(0.0, session.RestingFacilitySurfaceRadiusMetres);
    }

    [Fact]
    public void ContactRadiusNeverFallsBelowTerrain()
    {
        var session = TestCraftHelper.CreateSession(spawnOnPad: false, bodyId: 2);
        Assert.True(session.TryGetPrimaryContactRadius(out var contact));
        Assert.True(contact > 0, "terrain contact radius should be positive");
        Assert.Equal(0.0, session.RestingFacilitySurfaceRadiusMetres);
    }

    [Fact]
    public void LeavingThePadClearsTheRestingSurface()
    {
        var session = OnRelocatedPad();
        Assert.True(session.IsRestingOnPad);

        Assert.True(session.TryPrimaryPhys(out var phys, out _));
        var aloft = phys.Position.Normalized * (phys.Position.Magnitude + 5_000.0);
        session.SetPrimaryPhysics(phys with { Position = aloft });

        Assert.False(session.IsLanded);
        Assert.Equal(0.0, session.RestingFacilitySurfaceRadiusMetres);
    }

    [Fact]
    public void SupportQuerySetsRestingSurfaceToRoofRadius()
    {
        // Plan 044: the resting surface comes from the support query, not from a touchdown event.
        // A craft above the terrain with a support query reporting a roof radius must be held at
        // that radius, not at the terrain.
        var session = TestCraftHelper.CreateSession(spawnOnPad: true, bodyId: 2);
        Assert.True(session.TryGetPrimaryContactRadius(out var terrainContact));

        Assert.True(session.TryPrimaryPhys(out var phys, out var body));
        var roofRadius = terrainContact + 40.0;
        var up = phys.Position.Normalized;
        session.SetPrimaryPhysics(phys with { Position = up * roofRadius });

        // Report a supporting surface at the roof radius — this is what the probe's downward cast
        // would find if the craft were resting on a roof.
        session.ReportSupportingSurface(roofRadius);
        session.Step(1.0 / 60.0);

        Assert.True(session.RestingFacilitySurfaceRadiusMetres > 0,
            "support query must record what the craft is standing on");

        Assert.True(session.TryGetPrimaryContactRadius(out var heldAt));
        Assert.True(heldAt > terrainContact + 30.0,
            $"held at {heldAt:F2} m against a terrain contact of {terrainContact:F2} m — " +
            "the craft was pinned to the ground instead of the roof");
    }

    [Fact]
    public void SupportQueryReleaseIsImmediate()
    {
        // Plan 044: the surface is whatever the support query currently finds. When the query
        // reports nothing (craft drove off the roof edge), the surface is cleared immediately —
        // no quiet-step counter.
        var session = TestCraftHelper.CreateSession(spawnOnPad: true, bodyId: 2);
        Assert.True(session.TryGetPrimaryContactRadius(out var terrainContact));

        Assert.True(session.TryPrimaryPhys(out var phys, out _));
        session.SetPrimaryPhysics(phys with { Position = phys.Position.Normalized * (terrainContact + 40.0) });

        // Set a support surface.
        session.ReportSupportingSurface(terrainContact + 40.0);
        session.Step(1.0 / 60.0);
        Assert.True(session.RestingFacilitySurfaceRadiusMetres > 0);

        // Report nothing below — the craft has left the roof.
        session.ReportSupportingSurface(null);
        session.Step(1.0 / 60.0);

        Assert.Equal(0.0, session.RestingFacilitySurfaceRadiusMetres);
    }

    [Fact]
    public void NotMeasuringDoesNotReleaseARoofSurface()
    {
        // Map view, or a collision tree still building, means the probe does not measure at all.
        // That silence must not be read as "nothing below" — otherwise opening the map while
        // resting on a roof drops the craft off it.
        var session = TestCraftHelper.CreateSession(spawnOnPad: true, bodyId: 2);
        Assert.True(session.TryGetPrimaryContactRadius(out var terrainContact));

        Assert.True(session.TryPrimaryPhys(out var phys, out _));
        session.SetPrimaryPhysics(phys with { Position = phys.Position.Normalized * (terrainContact + 40.0) });

        // Set a support surface via the probe.
        session.ReportSupportingSurface(terrainContact + 40.0);
        session.Step(1.0 / 60.0);

        var held = session.RestingFacilitySurfaceRadiusMetres;
        Assert.True(held > 0);

        // Many steps with no ReportSupportingSurface call at all (simulates map view).
        for (var i = 0; i < 60; i++)
            session.Step(1.0 / 60.0);

        Assert.Equal(held, session.RestingFacilitySurfaceRadiusMetres, 6);
    }

    [Fact]
    public void LandedVesselStillReceivesFacilityContacts()
    {
        // A landed craft must still be corrected by facility contacts.
        var session = LandedAwayFromThePad();
        Assert.True(session.IsLanded);
        Assert.False(session.IsRestingOnPad);

        Assert.True(session.TryPrimaryPhys(out var phys, out var body));
        var theta = body.RotationAngleAt(session.UniversalTime);
        var posBodyFixed = Frames.BodyFixedFrame.FromInertial(phys.Position, theta);

        var up = posBodyFixed.Normalized;
        var seed = System.Math.Abs(up.X) < 0.9 ? new Math.Vec3(1, 0, 0) : new Math.Vec3(0, 1, 0);
        var lateral = (seed - up * Math.Vec3.Dot(seed, up)).Normalized;

        session.ReportFacilityContacts(
            new[] { new Physics.ObstacleContact(posBodyFixed, lateral, 2.0) },
            collisionReady: true);

        session.Step(1.0 / 60.0);

        Assert.True(session.TryPrimaryPhys(out var after, out _));
        var afterBodyFixed = Frames.BodyFixedFrame.FromInertial(
            after.Position, body.RotationAngleAt(session.UniversalTime));

        var lateralMoved = Math.Vec3.Dot(afterBodyFixed - posBodyFixed, lateral);
        Assert.True(lateralMoved > 0.5,
            $"landed craft moved {lateralMoved:F3} m along the contact normal; the correction was " +
            "swallowed by the surface hold");
    }

    private static DemoFreePlaySession LandedAwayFromThePad()
    {
        var session = OnRelocatedPad();
        Assert.True(session.TryPrimaryPhys(out var phys, out var body));

        var theta = body.RotationAngleAt(session.UniversalTime);
        var posBodyFixed = Frames.BodyFixedFrame.FromInertial(phys.Position, theta);
        var up = posBodyFixed.Normalized;
        var seed = System.Math.Abs(up.X) < 0.9 ? new Math.Vec3(1, 0, 0) : new Math.Vec3(0, 1, 0);
        var tangent = (seed - up * Math.Vec3.Dot(seed, up)).Normalized;

        var movedBodyFixed = posBodyFixed + tangent * 500.0;
        var movedInertial = Frames.BodyFixedFrame.ToInertial(movedBodyFixed, theta);
        session.SetPrimaryPhysics(phys with { Position = movedInertial });

        for (var i = 0; i < 240 && !session.IsLanded; i++)
            session.Step(1.0 / 60.0);

        Assert.True(session.IsLanded, "setup failed: craft never landed on terrain away from the pad");
        return session;
    }
}
