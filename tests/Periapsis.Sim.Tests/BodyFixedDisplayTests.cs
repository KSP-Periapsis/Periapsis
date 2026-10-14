// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 041: body-fixed display frame — unit tests verifying θ precision, round-trip correctness,
/// and consistency of BodyFixedFrame operations. Pure sim maths, zero engine types (ADR-002).
/// </summary>
public class BodyFixedDisplayTests
{
    /// <summary>
    /// FromInertial(ToInertial(p, θ), θ) == p within epsilon across a range of large UT values.
    /// If θ were stored as float while projection used double, this round-trip would diverge
    /// at large UT (the ~12 m arc error from plan 041). Using double throughout makes it invert.
    /// </summary>
    [Fact]
    public void ToInertial_FromInertial_roundtrip_within_epsilon_at_large_ut()
    {
        var p = new Vec3(100_000.0, -50_000.0, 0.0); // surface point on rotating body
        var theta = 3728401.0; // radians — corresponds to UT ≈ 1e6 s with period 43200

        var inertial = BodyFixedFrame.ToInertial(p, theta);
        var back = BodyFixedFrame.FromInertial(inertial, theta);

        // At factor 1 (1 display unit = 1 metre), float ULP at magnitude 600_000 is 0.0625 m.
        // We allow 0.01 m (1 cm) — much tighter than the original 6 cm shimmer but generous
        // enough that sub-millimetre drift wouldn't show.
        const double epsilon = 0.01;
        Assert.True(System.Math.Abs(back.X - p.X) < epsilon, $"X drift: {System.Math.Abs(back.X - p.X)}");
        Assert.True(System.Math.Abs(back.Y - p.Y) < epsilon, $"Y drift: {System.Math.Abs(back.Y - p.Y)}");
        Assert.True(System.Math.Abs(back.Z - p.Z) < epsilon, $"Z drift: {System.Math.Abs(back.Z - p.Z)}");
    }

    /// <summary>
    /// The same round-trip invariant holds at an even larger UT where a float θ would produce
    /// the worst-case divergence (~12 m of arc = ~10 km at 600 km radius). Double θ keeps it
    /// well under centimetre-level error.
    /// </summary>
    [Fact]
    public void Roundtrip_at_extreme_ut_keeps_sub_metre_error()
    {
        var p = new Vec3(600_000.0, 0.0, 0.0);
        var theta = 1e9; // extreme UT — hundreds of thousands of rotations

        var inertial = BodyFixedFrame.ToInertial(p, theta);
        var back = BodyFixedFrame.FromInertial(inertial, theta);

        const double epsilon = 1.0; // 1 metre at this scale is acceptable
        Assert.True(System.Math.Abs(back.X - p.X) < epsilon, $"X drift at extreme UT: {System.Math.Abs(back.X - p.X)}");
        Assert.True(System.Math.Abs(back.Y - p.Y) < epsilon, $"Y drift at extreme UT: {System.Math.Abs(back.Y - p.Y)}");
    }

    /// <summary>
    /// Composition: ToInertial(p, θ1) composed with FromInertial(..., θ1) cancels exactly.
    /// Also verifies: ToInertial(p, θ1) then FromInertial(..., θ2) does NOT cancel if θ1 ≠ θ2
    /// (they must match for reversal). This exercises the internal trigonometry directly.
    /// </summary>
    [Fact]
    public void ToInertial_then_FromInertial_cancels_when_theta_matches()
    {
        var p = new Vec3(100.0, 200.0, 0.0);
        var thetaA = 1.5;
        var thetaB = 2.7;

        var inertialA = BodyFixedFrame.ToInertial(p, thetaA);
        var recoveredA = BodyFixedFrame.FromInertial(inertialA, thetaA);
        var wrongTheta = BodyFixedFrame.FromInertial(inertialA, thetaB);

        const double eps = 1e-12;

        // Same theta cancels
        Assert.True(System.Math.Abs(recoveredA.X - p.X) < eps);
        Assert.True(System.Math.Abs(recoveredA.Y - p.Y) < eps);
        Assert.True(System.Math.Abs(recoveredA.Z - p.Z) < eps);

        // Different theta does not cancel
        Assert.True(System.Math.Abs(wrongTheta.X - p.X) > 10.0);
        Assert.True(System.Math.Abs(wrongTheta.Y - p.Y) > 10.0);
    }

    /// <summary>
    /// Zero-angle: both directions are identity.
    /// </summary>
    [Fact]
    public void ToInertial_zero_angle_is_identity()
    {
        var p = new Vec3(1.0, 2.0, 3.0);
        var result = BodyFixedFrame.ToInertial(p, 0.0);
        Assert.Equal(p.X, result.X);
        Assert.Equal(p.Y, result.Y);
        Assert.Equal(p.Z, result.Z);
    }

    /// <summary>
    /// Full rotation (2π) also gives identity (within floating-point tolerance).
    /// </summary>
    [Fact]
    public void ToInertial_full_rotation_within_epsilon()
    {
        var p = new Vec3(1.0, 2.0, 3.0);
        var result = BodyFixedFrame.ToInertial(p, 2.0 * System.Math.PI);
        const double eps = 1e-14;
        Assert.True(System.Math.Abs(result.X - p.X) < eps);
        Assert.True(System.Math.Abs(result.Y - p.Y) < eps);
        Assert.True(System.Math.Abs(result.Z - p.Z) < eps);
    }

    /// <summary>
    /// FromInertial is the exact inverse: fromInertial(vec, theta) == toInertial(vec, -theta).
    /// This means DisplayScale.RotateBodyFixed(R_z(-θ)) must match BodyFixedFrame.FromInertial
    /// signature for consistency.
    /// </summary>
    [Fact]
    public void FromInertial_equals_ToInertial_with_negated_theta()
    {
        var p = new Vec3(300.0, -150.0, 75.0);
        var theta = 4.2;

        var viaInverse = BodyFixedFrame.FromInertial(p, theta);
        var viaNegated = BodyFixedFrame.ToInertial(p, -theta);

        const double eps = 1e-14;
        Assert.True(System.Math.Abs(viaInverse.X - viaNegated.X) < eps);
        Assert.True(System.Math.Abs(viaInverse.Y - viaNegated.Y) < eps);
        Assert.True(System.Math.Abs(viaInverse.Z - viaNegated.Z) < eps);
    }
}
