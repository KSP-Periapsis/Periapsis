using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// The resting-surface rule (plan 042b Block 1): the surface hold holds a craft at the greater of the
/// terrain contact radius and whatever raised surface it is standing on.
///
/// <para>Block 1 is a <b>behaviour-preserving refactor</b> — it generalises the launch pad's hand-built
/// special case without changing what the pad does. The gate is that the pad's contact radius comes out
/// exactly <see cref="DemoFreePlaySession.PadRestBodyFixedPosition"/>'s magnitude, asserted against that
/// property rather than against a recomputation through the new code path (042b's task doc is explicit
/// about this: a test that recomputes the expression it is checking tests nothing).</para>
/// </summary>
public class RestingSurfaceTests
{
    // Clear of the aft-clearance term, so the deck plane sits well above the sampled terrain.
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

        // Asserted against the pad's own published rest position, not against a re-derivation of
        // RestingSurfaceRadius. If the Block 1 refactor changed the pad at all, this is where it shows.
        Assert.Equal(session.PadRestBodyFixedPosition.Magnitude, contact, 9);
    }

    [Fact]
    public void PadOnDeckRecordsNoFacilitySurface()
    {
        var session = OnRelocatedPad();

        // The pad is resolved live rather than recorded — see _restingSurfaceRadiusMetres's remarks on
        // why (AftClearance assignment order differs between Create and TryLoadCraft). A pad craft must
        // therefore report no recorded facility surface, or the two mechanisms are double-counting.
        Assert.Equal(0.0, session.RestingFacilitySurfaceRadiusMetres);
    }

    [Fact]
    public void ContactRadiusNeverFallsBelowTerrain()
    {
        // A craft away from the pad rests on terrain, and the resting-surface term must not lower that.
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

        // Putting the craft somewhere else must clear every "standing on" claim — a surface that is set
        // and never cleared holds the craft at that altitude over open ground, which is the failure
        // direction 042b's verification table calls out.
        Assert.True(session.TryPrimaryPhys(out var phys, out _));
        var aloft = phys.Position.Normalized * (phys.Position.Magnitude + 5_000.0);
        session.SetPrimaryPhysics(phys with { Position = aloft });

        Assert.False(session.IsLanded);
        Assert.Equal(0.0, session.RestingFacilitySurfaceRadiusMetres);
    }

    [Fact]
    public void RoofTouchdownIsHeldAtTheRoofNotTheTerrain()
    {
        // The reported defect: a craft that lands on a building is teleported to the terrain at its
        // base on the following frame, because ApplySurfaceHold pins to SurfaceQuery.ContactRadius.
        var session = TestCraftHelper.CreateSession(spawnOnPad: true, bodyId: 2);
        Assert.True(session.TryGetPrimaryContactRadius(out var terrainContact));

        // Put the craft well above the pad/terrain, descending gently, as if over a roof.
        Assert.True(session.TryPrimaryPhys(out var phys, out var body));
        var roofRadius = terrainContact + 40.0;
        var up = phys.Position.Normalized;
        session.SetPrimaryPhysics(phys with { Position = up * roofRadius });

        // Report an upward-normal contact with a small overlap — a touchdown on a roof.
        Assert.True(session.TryPrimaryPhys(out var aloft, out _));
        var theta = body.RotationAngleAt(session.UniversalTime);
        var posBodyFixed = Frames.BodyFixedFrame.FromInertial(aloft.Position, theta);
        var normalBodyFixed = posBodyFixed.Normalized;
        session.ReportFacilityContacts(
            new[] { new Physics.ObstacleContact(posBodyFixed, normalBodyFixed, 0.10) },
            collisionReady: true);

        session.Step(1.0 / 60.0);

        Assert.True(session.IsLanded);
        Assert.True(session.RestingFacilitySurfaceRadiusMetres > 0,
            "touchdown on a facility surface must record what the craft is standing on");

        Assert.True(session.TryGetPrimaryContactRadius(out var heldAt));
        Assert.True(heldAt > terrainContact + 30.0,
            $"held at {heldAt:F2} m against a terrain contact of {terrainContact:F2} m — " +
            "the craft was pinned to the ground instead of the roof");
    }

    [Fact]
    public void ARoofSurfaceIsReleasedOnceNothingIsTouching()
    {
        // The opposite failure direction: a surface that is set and never cleared holds the craft at
        // roof altitude over open ground after it drives off the edge.
        var session = TestCraftHelper.CreateSession(spawnOnPad: true, bodyId: 2);
        Assert.True(session.TryGetPrimaryContactRadius(out var terrainContact));

        Assert.True(session.TryPrimaryPhys(out var phys, out var body));
        session.SetPrimaryPhysics(phys with { Position = phys.Position.Normalized * (terrainContact + 40.0) });

        Assert.True(session.TryPrimaryPhys(out var aloft, out _));
        var theta = body.RotationAngleAt(session.UniversalTime);
        var posBodyFixed = Frames.BodyFixedFrame.FromInertial(aloft.Position, theta);
        session.ReportFacilityContacts(
            new[] { new Physics.ObstacleContact(posBodyFixed, posBodyFixed.Normalized, 0.10) },
            collisionReady: true);
        session.Step(1.0 / 60.0);
        Assert.True(session.RestingFacilitySurfaceRadiusMetres > 0);

        // Now nothing is touching — but the probe still MEASURES, and reports an empty set. That is
        // the signal that the craft has left; silence (no report at all) is not, and is tested below.
        var nothing = System.Array.Empty<Physics.ObstacleContact>();

        session.ReportFacilityContacts(nothing, collisionReady: true);
        session.Step(1.0 / 60.0);
        Assert.True(session.RestingFacilitySurfaceRadiusMetres > 0,
            "one quiet step must not release the surface — that is a dropped frame, not a departure");

        for (var i = 0; i < 20; i++)
        {
            session.ReportFacilityContacts(nothing, collisionReady: true);
            session.Step(1.0 / 60.0);
        }

        Assert.Equal(0.0, session.RestingFacilitySurfaceRadiusMetres);
    }

    [Fact]
    public void NotMeasuringDoesNotReleaseARoofSurface()
    {
        // Map view, or a collision tree still building, means the probe does not measure at all. That
        // silence must not be read as "nothing touching" — otherwise opening the map while resting on
        // a roof drops the craft off it.
        var session = TestCraftHelper.CreateSession(spawnOnPad: true, bodyId: 2);
        Assert.True(session.TryGetPrimaryContactRadius(out var terrainContact));

        Assert.True(session.TryPrimaryPhys(out var phys, out var body));
        session.SetPrimaryPhysics(phys with { Position = phys.Position.Normalized * (terrainContact + 40.0) });

        Assert.True(session.TryPrimaryPhys(out var aloft, out _));
        var theta = body.RotationAngleAt(session.UniversalTime);
        var posBodyFixed = Frames.BodyFixedFrame.FromInertial(aloft.Position, theta);
        session.ReportFacilityContacts(
            new[] { new Physics.ObstacleContact(posBodyFixed, posBodyFixed.Normalized, 0.10) },
            collisionReady: true);
        session.Step(1.0 / 60.0);

        var held = session.RestingFacilitySurfaceRadiusMetres;
        Assert.True(held > 0);

        // Many steps with no report at all.
        for (var i = 0; i < 60; i++)
            session.Step(1.0 / 60.0);

        Assert.Equal(held, session.RestingFacilitySurfaceRadiusMetres, 6);
    }

    [Fact]
    public void LandedVesselStillReceivesFacilityContacts()
    {
        // Symptom 2: both sides of the seam used to early-return on IsLanded, which made rover
        // collision unreachable rather than weak. A landed craft must still be corrected.
        //
        // Landed *off the pad* deliberately. On the deck, ApplySurfaceHold takes the PinToPad branch,
        // which pins to the pad's own position and so discards any lateral correction — correct for a
        // craft bolted to the pad, and not the case this invariant is about. Off the deck the hold
        // uses PinToRadius, which preserves direction and sets magnitude, so a lateral push survives.
        var session = LandedAwayFromThePad();
        Assert.True(session.IsLanded);
        Assert.False(session.IsRestingOnPad);

        Assert.True(session.TryPrimaryPhys(out var phys, out var body));
        var theta = body.RotationAngleAt(session.UniversalTime);
        var posBodyFixed = Frames.BodyFixedFrame.FromInertial(phys.Position, theta);

        // A wall: normal perpendicular to local up, pushing the craft sideways.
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

    /// <summary>
    /// A craft resting on terrain, well clear of the pad footprint, so the surface hold uses
    /// <c>PinToRadius</c> rather than the pad's own pin.
    /// </summary>
    private static DemoFreePlaySession LandedAwayFromThePad()
    {
        var session = OnRelocatedPad();
        Assert.True(session.TryPrimaryPhys(out var phys, out var body));

        var theta = body.RotationAngleAt(session.UniversalTime);
        var posBodyFixed = Frames.BodyFixedFrame.FromInertial(phys.Position, theta);
        var up = posBodyFixed.Normalized;
        var seed = System.Math.Abs(up.X) < 0.9 ? new Math.Vec3(1, 0, 0) : new Math.Vec3(0, 1, 0);
        var tangent = (seed - up * Math.Vec3.Dot(seed, up)).Normalized;

        // 500 m along the surface is far outside the pad's ~10 m footprint.
        var movedBodyFixed = posBodyFixed + tangent * 500.0;
        var movedInertial = Frames.BodyFixedFrame.ToInertial(movedBodyFixed, theta);
        session.SetPrimaryPhysics(phys with { Position = movedInertial });

        // Let the ordinary terrain touchdown path take it.
        for (var i = 0; i < 240 && !session.IsLanded; i++)
            session.Step(1.0 / 60.0);

        Assert.True(session.IsLanded, "setup failed: craft never landed on terrain away from the pad");
        return session;
    }
}
