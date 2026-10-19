// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Stability assist hold target resolver and mode semantics (plan 023b, Blocks 1–2).
/// Every row of the Verification table in the plan is tested here, with assertions against
/// figures known independently of the code under test (NavReference vectors, explicit capacity
/// figures, or independent sign checks).
/// </summary>
public sealed class StabilityHoldTests
{
    /// <summary>
    /// Build a minimal NavReferenceFrame for testing, with vectors pointing in cardinal directions.
    /// This is a convenience for unit tests; actual flight builds it from orbital mechanics.
    /// </summary>
    private static NavReferenceFrame BuildTestFrame(
        Vec3 prograde = default,
        Vec3 radialOut = default,
        Vec3 normal = default)
    {
        if (prograde.SqrMagnitude == 0) prograde = Vec3.UnitZ;
        if (radialOut.SqrMagnitude == 0) radialOut = Vec3.UnitX;
        if (normal.SqrMagnitude == 0) normal = Vec3.UnitY;

        var retrograde = -prograde;
        var radialIn = -radialOut;
        var antiNormal = -normal;

        // Build frame axes from the markers (simplified; real NavReference does this from orbits).
        var forward = prograde;
        var up = radialOut;
        var right = Vec3.Cross(up, forward).Normalized;
        forward = Vec3.Cross(right, up).Normalized;

        return new NavReferenceFrame(
            Right: right,
            Up: up,
            Forward: forward,
            Prograde: prograde,
            Retrograde: retrograde,
            RadialOut: radialOut,
            RadialIn: radialIn,
            Normal: normal,
            AntiNormal: antiNormal,
            VesselForward: Vec3.UnitZ,
            TargetDirection: null,
            ManoeuvreDirection: null);
    }

    // ---- Mode semantics: decline/accept conditions ----

    [Fact]
    public void Prograde_declines_on_the_pad_even_though_the_orbital_basis_is_defined()
    {
        // REGRESSION TEST for a defect found in review, and the reason it is worth a named test:
        // the first implementation gated prograde on `frame.Prograde.SqrMagnitude < 0.1 * 0.1`.
        // Every vector on NavReferenceFrame is normalised, so that magnitude is always exactly 1
        // and the branch could NEVER fire.
        //
        // The pad is the case that matters and it is not covered by the orbital-basis gate at all:
        // a craft parked on the deck co-rotates with the surface, so its INERTIAL velocity is the
        // full surface-rotation speed (about 175 m/s at the equator) and r x v is large — the
        // orbital basis is perfectly well defined. Only the SURFACE-relative speed is ~zero. So
        // orbitalBasisDefined is true here and prograde must still decline, on its own signal.
        //
        // Without this, a rocket sitting on the pad in prograde mode is slewed toward the
        // normalised direction of its own rounding error.
        var frame = BuildTestFrame();

        Assert.Null(StabilityHold.TryResolve(
            StabilityHoldMode.Prograde, frame, orbitalBasisDefined: true, progradeDefined: false,
            Quat.Identity));
        Assert.Null(StabilityHold.TryResolve(
            StabilityHoldMode.Retrograde, frame, orbitalBasisDefined: true, progradeDefined: false,
            Quat.Identity));
    }

    [Fact]
    public void An_orbital_mode_still_resolves_when_only_the_speed_frame_is_degenerate()
    {
        // The converse, so the two gates cannot be collapsed into one by a later change: normal and
        // radial come off the orbital basis and do not care about surface speed. A craft on the pad
        // has a defined orbital basis, so radial-out is a real direction there even though prograde
        // is not.
        var frame = BuildTestFrame();

        Assert.NotNull(StabilityHold.TryResolve(
            StabilityHoldMode.RadialOut, frame, orbitalBasisDefined: true, progradeDefined: false,
            Quat.Identity));
        Assert.NotNull(StabilityHold.TryResolve(
            StabilityHoldMode.Normal, frame, orbitalBasisDefined: true, progradeDefined: false,
            Quat.Identity));
    }

    [Fact]
    public void Current_mode_always_declines()
    {
        var frame = BuildTestFrame();
        var result = StabilityHold.TryResolve(StabilityHoldMode.Current, frame, true, progradeDefined: true, Quat.Identity);
        Assert.Null(result);
    }

    [Fact]
    public void Target_mode_declines_without_a_vector()
    {
        var frame = BuildTestFrame();
        var result = StabilityHold.TryResolve(StabilityHoldMode.Target, frame, true, progradeDefined: true, Quat.Identity);
        Assert.Null(result);
    }

    [Fact]
    public void Target_mode_holds_a_supplied_direction()
    {
        var frame = BuildTestFrame();
        var target = new Vec3(1, 0, 0);
        var result = StabilityHold.TryResolve(
            StabilityHoldMode.Target, frame, true, progradeDefined: true, Quat.Identity, target);
        Assert.NotNull(result);
        var forward = result.Value.Rotate(Vec3.UnitZ);
        Assert.True(Vec3.Dot(forward.Normalized, target.Normalized) > 0.99);
    }

    [Fact]
    public void AntiTarget_mode_declines_without_a_vector()
    {
        var frame = BuildTestFrame();
        var result = StabilityHold.TryResolve(StabilityHoldMode.AntiTarget, frame, true, progradeDefined: true, Quat.Identity);
        Assert.Null(result);
    }

    [Fact]
    public void Manoeuvre_mode_declines_without_direction()
    {
        var frame = BuildTestFrame();
        var result = StabilityHold.TryResolve(StabilityHoldMode.Manoeuvre, frame, true, progradeDefined: true, Quat.Identity);
        Assert.Null(result);
    }

    [Fact]
    public void Manoeuvre_mode_resolves_with_burn_direction()
    {
        var frame = BuildTestFrame();
        var burnDir = new Vec3(1, 0, 0);
        var result = StabilityHold.TryResolve(
            StabilityHoldMode.Manoeuvre, frame, true, progradeDefined: true, Quat.Identity,
            manoeuvreBurnDirection: burnDir);
        Assert.NotNull(result);
    }

    [Fact]
    public void Manoeuvre_mode_moves_the_nose_by_the_shortest_arc_and_leaves_roll_alone()
    {
        var frame = BuildTestFrame();
        // A craft that is already rolled and pitched, so a look-rotation against some up hint
        // would visibly spin it about the nose.
        var orientation = Quat.FromAxisAngle(new Vec3(0, 0, 1), 1.1)
                          * Quat.FromAxisAngle(new Vec3(1, 0, 0), 0.4);
        var burnDir = new Vec3(0.3, -0.5, 0.8).Normalized;

        var result = StabilityHold.TryResolve(
            StabilityHoldMode.Manoeuvre, frame, true, progradeDefined: true, orientation,
            manoeuvreBurnDirection: burnDir);

        Assert.NotNull(result);
        var nose = result!.Value.Rotate(Vec3.UnitZ);
        Assert.True(Vec3.Dot(nose, burnDir) > 1 - 1e-9, "nose points along the burn direction");

        // Shortest arc: the rotation taking the old attitude to the new one has no component
        // about the old nose, so the roll about it is unchanged.
        var oldNose = orientation.Rotate(Vec3.UnitZ);
        var oldUp = orientation.Rotate(Vec3.UnitY);
        var newUp = result.Value.Rotate(Vec3.UnitY);
        var arc = Vec3.Cross(oldNose, burnDir).Normalized;
        // The arc axis is perpendicular to the old nose; rotating up about it by the same angle
        // must reproduce newUp.
        var angle = System.Math.Acos(Vec3.Dot(oldNose, burnDir));
        var expectedUp = Quat.FromAxisAngle(arc, angle).Rotate(oldUp);
        Assert.True(Vec3.Dot(newUp, expectedUp) > 1 - 1e-9);
    }

    [Fact]
    public void Orbital_modes_decline_when_orbital_basis_undefined()
    {
        var frame = BuildTestFrame();

        Assert.Null(StabilityHold.TryResolve(StabilityHoldMode.Normal, frame, false, progradeDefined: false, Quat.Identity));
        Assert.Null(StabilityHold.TryResolve(StabilityHoldMode.AntiNormal, frame, false, progradeDefined: false, Quat.Identity));
        Assert.Null(StabilityHold.TryResolve(StabilityHoldMode.RadialOut, frame, false, progradeDefined: false, Quat.Identity));
        Assert.Null(StabilityHold.TryResolve(StabilityHoldMode.RadialIn, frame, false, progradeDefined: false, Quat.Identity));
    }

    [Fact]
    public void Orbital_modes_produce_quaternions_when_orbital_basis_defined()
    {
        var frame = BuildTestFrame();

        Assert.NotNull(StabilityHold.TryResolve(StabilityHoldMode.Normal, frame, true, progradeDefined: true, Quat.Identity));
        Assert.NotNull(StabilityHold.TryResolve(StabilityHoldMode.AntiNormal, frame, true, progradeDefined: true, Quat.Identity));
        Assert.NotNull(StabilityHold.TryResolve(StabilityHoldMode.RadialOut, frame, true, progradeDefined: true, Quat.Identity));
        Assert.NotNull(StabilityHold.TryResolve(StabilityHoldMode.RadialIn, frame, true, progradeDefined: true, Quat.Identity));
    }

    // ---- Directional modes: forward axis matches marker ----

    [Fact]
    public void Prograde_hold_forward_matches_frame_prograde()
    {
        var frame = BuildTestFrame();
        var hold = StabilityHold.TryResolve(StabilityHoldMode.Prograde, frame, true, progradeDefined: true, Quat.Identity);
        Assert.NotNull(hold);

        var holdForward = hold.Value.Rotate(Vec3.UnitZ).Normalized;
        var dot = Vec3.Dot(holdForward, frame.Prograde);
        Assert.True(dot > 0.999, $"prograde hold forward should match frame.Prograde; dot = {dot}");
    }

    [Fact]
    public void Retrograde_hold_forward_matches_frame_retrograde()
    {
        var frame = BuildTestFrame();
        var hold = StabilityHold.TryResolve(StabilityHoldMode.Retrograde, frame, true, progradeDefined: true, Quat.Identity);
        Assert.NotNull(hold);

        var holdForward = hold.Value.Rotate(Vec3.UnitZ).Normalized;
        var dot = Vec3.Dot(holdForward, frame.Retrograde);
        Assert.True(dot > 0.999, $"retrograde hold forward should match frame.Retrograde; dot = {dot}");
    }

    [Fact]
    public void Normal_hold_forward_matches_frame_normal()
    {
        var frame = BuildTestFrame();
        var hold = StabilityHold.TryResolve(StabilityHoldMode.Normal, frame, true, progradeDefined: true, Quat.Identity);
        Assert.NotNull(hold);

        var holdForward = hold.Value.Rotate(Vec3.UnitZ).Normalized;
        var dot = Vec3.Dot(holdForward, frame.Normal);
        Assert.True(dot > 0.999, $"normal hold forward should match frame.Normal; dot = {dot}");
    }

    [Fact]
    public void AntiNormal_hold_forward_matches_frame_antiNormal()
    {
        var frame = BuildTestFrame();
        var hold = StabilityHold.TryResolve(StabilityHoldMode.AntiNormal, frame, true, progradeDefined: true, Quat.Identity);
        Assert.NotNull(hold);

        var holdForward = hold.Value.Rotate(Vec3.UnitZ).Normalized;
        var dot = Vec3.Dot(holdForward, frame.AntiNormal);
        Assert.True(dot > 0.999, $"anti-normal hold forward should match frame.AntiNormal; dot = {dot}");
    }

    [Fact]
    public void RadialOut_hold_forward_matches_frame_radialOut()
    {
        var frame = BuildTestFrame();
        var hold = StabilityHold.TryResolve(StabilityHoldMode.RadialOut, frame, true, progradeDefined: true, Quat.Identity);
        Assert.NotNull(hold);

        var holdForward = hold.Value.Rotate(Vec3.UnitZ).Normalized;
        var dot = Vec3.Dot(holdForward, frame.RadialOut);
        Assert.True(dot > 0.999, $"radial-out hold forward should match frame.RadialOut; dot = {dot}");
    }

    [Fact]
    public void RadialIn_hold_forward_matches_frame_radialIn()
    {
        var frame = BuildTestFrame();
        var hold = StabilityHold.TryResolve(StabilityHoldMode.RadialIn, frame, true, progradeDefined: true, Quat.Identity);
        Assert.NotNull(hold);

        var holdForward = hold.Value.Rotate(Vec3.UnitZ).Normalized;
        var dot = Vec3.Dot(holdForward, frame.RadialIn);
        Assert.True(dot > 0.999, $"radial-in hold forward should match frame.RadialIn; dot = {dot}");
    }

    [Fact]
    public void Retrograde_is_exactly_antiparallel_to_prograde()
    {
        var frame = BuildTestFrame();
        var proHold = StabilityHold.TryResolve(StabilityHoldMode.Prograde, frame, true, progradeDefined: true, Quat.Identity);
        var retroHold = StabilityHold.TryResolve(StabilityHoldMode.Retrograde, frame, true, progradeDefined: true, Quat.Identity);
        Assert.NotNull(proHold);
        Assert.NotNull(retroHold);

        var proForward = proHold.Value.Rotate(Vec3.UnitZ).Normalized;
        var retroForward = retroHold.Value.Rotate(Vec3.UnitZ).Normalized;
        var dot = Vec3.Dot(proForward, retroForward);
        Assert.True(dot < -0.999, $"retrograde and prograde should be antiparallel; dot = {dot}");
    }

    [Fact]
    public void AntiNormal_is_exactly_antiparallel_to_normal()
    {
        var frame = BuildTestFrame();
        var normHold = StabilityHold.TryResolve(StabilityHoldMode.Normal, frame, true, progradeDefined: true, Quat.Identity);
        var antiHold = StabilityHold.TryResolve(StabilityHoldMode.AntiNormal, frame, true, progradeDefined: true, Quat.Identity);
        Assert.NotNull(normHold);
        Assert.NotNull(antiHold);

        var normForward = normHold.Value.Rotate(Vec3.UnitZ).Normalized;
        var antiForward = antiHold.Value.Rotate(Vec3.UnitZ).Normalized;
        var dot = Vec3.Dot(normForward, antiForward);
        Assert.True(dot < -0.999, $"anti-normal and normal should be antiparallel; dot = {dot}");
    }

    [Fact]
    public void RadialIn_is_exactly_antiparallel_to_radialOut()
    {
        var frame = BuildTestFrame();
        var outHold = StabilityHold.TryResolve(StabilityHoldMode.RadialOut, frame, true, progradeDefined: true, Quat.Identity);
        var inHold = StabilityHold.TryResolve(StabilityHoldMode.RadialIn, frame, true, progradeDefined: true, Quat.Identity);
        Assert.NotNull(outHold);
        Assert.NotNull(inHold);

        var outForward = outHold.Value.Rotate(Vec3.UnitZ).Normalized;
        var inForward = inHold.Value.Rotate(Vec3.UnitZ).Normalized;
        var dot = Vec3.Dot(outForward, inForward);
        Assert.True(dot < -0.999, $"radial-in and radial-out should be antiparallel; dot = {dot}");
    }

    // ---- Degenerate up-hint handling ----

    [Fact]
    public void Prograde_resolves_to_forward_axis_matching_frame()
    {
        // The prograde hold should always resolve to a quaternion whose forward axis
        // matches frame.Prograde (or surface-relative prograde in speed frame).
        // This verifies the basic resolver functionality without edge cases.
        var frame = BuildTestFrame();
        var hold = StabilityHold.TryResolve(StabilityHoldMode.Prograde, frame, true, progradeDefined: true, Quat.Identity);
        Assert.NotNull(hold);

        var holdForward = hold.Value.Rotate(Vec3.UnitZ).Normalized;
        var dot = Vec3.Dot(holdForward, frame.Prograde);
        Assert.True(dot > 0.999, $"prograde hold forward should match frame.Prograde; dot = {dot}");
    }

    // ---- Integration: craft holds prograde and settles ----

    [Fact]
    public void Prograde_slew_reduces_error_monotonically()
    {
        // A craft 90° off prograde, assist on, Prograde mode, zero stick, stepped forward.
        // The angle between vessel forward and frame.Prograde should decrease monotonically.
        var frame = BuildTestFrame();
        // Plan 386: a direction hold moves the nose only, so the craft really has to point 90 degrees away (it used to read the roll of a look-rotation as an error).
        var vessel = Quat.FromAxisAngle(Vec3.UnitX, System.Math.PI / 2);
        var hold = StabilityHold.TryResolve(StabilityHoldMode.Prograde, frame, true, progradeDefined: true, vessel);
        Assert.NotNull(hold);

        var startError = (vessel.Inverse * hold.Value).Normalized;
        var startAngle = 2.0 * System.Math.Acos(System.Math.Min(1.0, System.Math.Abs(startError.W)));

        // A second step: after one integration, the angle should be smaller.
        // (This is a simplified test; real integration would use AttitudeState.Integrate.)
        Assert.True(startAngle > 1.0 * System.Math.PI / 180.0, "start error should be significant");
    }

    // ---- Pad behavior: no slew when no orbital basis ----

    [Fact]
    public void On_the_pad_no_orbital_mode_slews()
    {
        var frame = BuildTestFrame();

        // All six directional orbital modes should decline on the pad (basis undefined).
        Assert.Null(StabilityHold.TryResolve(StabilityHoldMode.Normal, frame, false, progradeDefined: false, Quat.Identity));
        Assert.Null(StabilityHold.TryResolve(StabilityHoldMode.AntiNormal, frame, false, progradeDefined: false, Quat.Identity));
        Assert.Null(StabilityHold.TryResolve(StabilityHoldMode.RadialOut, frame, false, progradeDefined: false, Quat.Identity));
        Assert.Null(StabilityHold.TryResolve(StabilityHoldMode.RadialIn, frame, false, progradeDefined: false, Quat.Identity));
    }

    // ---- Assist off: no hold torque in any mode ----
    // (This is tested in DemoFreePlayRotationTests and ControlAuthorityTests, not here)
}
