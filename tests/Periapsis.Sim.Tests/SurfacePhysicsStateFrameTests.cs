// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

/// <summary>
/// <see cref="CraftSpawn.SurfacePhysicsState"/>'s <c>bodyFixedPosition</c> parameter is body-fixed
/// (rotating-frame) coordinates, but <see cref="Periapsis.Sim.Physics.PhysicsState.Position"/> is
/// documented and used everywhere as INERTIAL. These pin the conversion at a nonzero universal
/// time, which the existing SurfaceSpawnTests coverage never exercised — every one of those calls
/// <c>SurfacePhysicsState</c> at UT 0, where the two frames coincide and a missing conversion is
/// invisible.
/// <para>
/// The bug this guards: a mid-session respawn (Revert to launch site) at any UT other than 0
/// stored the raw body-fixed point straight into <c>Position</c>. The generic landed-vessel render
/// path takes that value at face value as inertial and de-spins it AGAIN by the body's rotation
/// since UT 0, so the craft rendered kilometres from the point it was actually told to spawn at —
/// the error equal to the body's own rotation arc-length over the elapsed universal time.
/// </para>
/// </summary>
public class SurfacePhysicsStateFrameTests
{
    // Same fixture shape as RotationCorotationTests' RotatingBody: a real rotation period is the
    // whole point, since RotationAngleAt returns 0 (masking the bug) when one is absent.
    private static readonly BodyRecord RotatingBody = new(
        Id: 1,
        Mu: 3.5316e12,
        SphereOfInfluenceRadius: 5_000_000,
        ParentId: null,
        EquatorialRadius: 6_000_000,
        RotationPeriod: 45_480,
        InitialPhase: 0) { Name = "RotBody" };

    [Fact]
    public void AtUniversalTimeZero_positionIsTheBodyFixedPointUnrotated()
    {
        // The one case every existing SurfacePhysicsState test already covers — kept here as the
        // baseline the nonzero-UT case is measured against.
        var bodyFixed = new Vec3(6_000_500, 0, 0);
        var phys = CraftSpawn.SurfacePhysicsState(RotatingBody, universalTime: 0, mass: 1000,
            bodyFixedPosition: bodyFixed);

        Assert.Equal(bodyFixed.X, phys.Position.X, precision: 9);
        Assert.Equal(bodyFixed.Y, phys.Position.Y, precision: 9);
        Assert.Equal(bodyFixed.Z, phys.Position.Z, precision: 9);
    }

    [Fact]
    public void AtANonzeroUniversalTime_positionIsInertialNotTheRawBodyFixedPoint()
    {
        // Enough elapsed time that the body has visibly rotated - if this were still the raw
        // body-fixed value, X/Y would be unchanged from the UT-0 case above instead of rotated.
        var bodyFixed = new Vec3(6_000_500, 0, 0);
        const double ut = 400.0;
        var angle = RotatingBody.RotationAngleAt(ut);
        Assert.True(System.Math.Abs(angle) > 0.01, "fixture must actually rotate over this UT");

        var phys = CraftSpawn.SurfacePhysicsState(RotatingBody, universalTime: ut, mass: 1000,
            bodyFixedPosition: bodyFixed);

        var expectedInertial = BodyFixedFrame.ToInertial(bodyFixed, angle);
        Assert.Equal(expectedInertial.X, phys.Position.X, precision: 6);
        Assert.Equal(expectedInertial.Y, phys.Position.Y, precision: 6);
        Assert.Equal(expectedInertial.Z, phys.Position.Z, precision: 6);

        // And explicitly NOT the raw body-fixed point - the exact failure mode measured in the
        // running game (about 1.3 km off at Kerbin's radius over 7.7 s).
        var driftMetres = (phys.Position - bodyFixed).Magnitude;
        Assert.True(driftMetres > 1.0,
            $"expected the inertial position to differ from the raw body-fixed point; drift was only {driftMetres:F3} m");
    }

    [Fact]
    public void TheStoredPositionRoundTripsBackToTheRequestedBodyFixedPointViaFromInertial()
    {
        // This is exactly PartVesselRenderer.TryAttachLanded's own computation: take
        // PhysicsState.Position, de-spin by the CURRENT rotation angle, and expect the original
        // body-fixed spawn point back. If SurfacePhysicsState ever regresses to storing the raw
        // body-fixed value again, this round trip silently doubles the rotation instead and lands
        // far from the requested point - which is precisely how this bug was invisible until a
        // respawn happened away from the pad's special-cased render path.
        var bodyFixed = new Vec3(-1_200_000, 5_800_000, 40_000);
        const double ut = 12_345.0;

        var phys = CraftSpawn.SurfacePhysicsState(RotatingBody, universalTime: ut, mass: 1000,
            bodyFixedPosition: bodyFixed);

        var recovered = BodyFixedFrame.FromInertial(phys.Position, RotatingBody.RotationAngleAt(ut));

        Assert.Equal(bodyFixed.X, recovered.X, precision: 6);
        Assert.Equal(bodyFixed.Y, recovered.Y, precision: 6);
        Assert.Equal(bodyFixed.Z, recovered.Z, precision: 6);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(10_000.0)]
    [InlineData(22_740.0)]
    [InlineData(40_000.0)]
    public void Velocity_is_the_ground_speed_at_the_inertial_position_at_any_start_time(double ut)
    {
        // Plan 221: the velocity was computed from the body-fixed point, i.e. rotated by -theta against Position.
        var s = CraftSpawn.SurfacePhysicsState(RotatingBody, ut, mass: 1000);
        var expected = BodyFixedFrame.SurfaceVelocity(s.Position, RotatingBody.RotationPeriod);
        Assert.Equal(expected.X, s.Velocity.X, 6);
        Assert.Equal(expected.Y, s.Velocity.Y, 6);
        Assert.Equal(0.0, s.Velocity.Z, 6);
        // And relative to the rotating ground it is at rest.
        var theta = RotatingBody.RotationAngleAt(ut);
        var relative = BodyFixedFrame.FromInertial(s.Velocity - expected, theta);
        Assert.Equal(0.0, relative.Magnitude, 6);
    }
}
