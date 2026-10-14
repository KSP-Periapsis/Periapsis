// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 059 Block B2: geography tests that verify the prograde spin and right-handed navball
/// produce the expected real-world relationships — surface velocity at the pad points along
/// heading 90° (east), and the navball's east is geographic east.
/// </summary>
public class ProgradeGeographyTests
{
    /// <summary>
    /// At any point on the equator, the surface velocity (ω × r with ω = +2π/T ẑ) points along +Y.
    /// The navball's heading-90° direction (right = east = Forward × Up) should also point along +Y
    /// at that same location. These two must agree.
    /// </summary>
    [Fact]
    public void Surface_velocity_at_equator_agrees_with_navball_heading_90()
    {
        const double R = 600_000;
        const double period = 21600;

        // Point on the equator at longitude 0 (+X axis).
        var position = new Vec3(R, 0, 0);

        // Surface velocity: ω × r with ω = (0, 0, +2π/T).
        var surfVel = BodyFixedFrame.SurfaceVelocity(position, period);
        Assert.True(surfVel.Magnitude > 0, "surface velocity should be non-zero");
        var surfVelDir = surfVel.Normalized;

        // Navball frame at the same position with zero velocity (surface frame).
        var frame = NavReference.Compute(
            position,
            velocityRelative: Vec3.Zero,
            vesselOrientation: Quat.Identity,
            viewMode: FlightViewMode.Surface,
            bodyRotationPeriodSeconds: period);

        // Heading 90° = frame.Right (east).
        var heading90Dir = frame.Right;

        // Both should point in the same direction (+Y at +X on the equator).
        var alignment = Vec3.Dot(surfVelDir, heading90Dir);
        Assert.True(alignment > 0.999,
            $"surface velocity direction {surfVelDir} should agree with heading-90° {heading90Dir}, alignment={alignment}");
    }

    /// <summary>
    /// At +X on the equator, east is +Y (geographic). The navball's Right vector should be +Y.
    /// </summary>
    [Fact]
    public void Navball_east_at_plus_x_is_plus_y()
    {
        var position = new Vec3(600_000, 0, 0);
        var frame = NavReference.Compute(
            position, Vec3.Zero, Quat.Identity, FlightViewMode.Surface);

        // At +X: up = +X, north (forward) = +Z, east (right) = +Y.
        Assert.True(System.Math.Abs(frame.Right.Y - 1.0) < 1e-9,
            $"east at +X should be +Y, got {frame.Right}");
    }

    /// <summary>
    /// Surface velocity is ω × r with ω = +2π/T ẑ (prograde). At (R, 0, 0) this gives (0, +ωR, 0).
    /// </summary>
    [Fact]
    public void SurfaceVelocity_at_plus_x_points_along_plus_y()
    {
        const double R = 600_000;
        const double period = 21600;
        var v = BodyFixedFrame.SurfaceVelocity(new Vec3(R, 0, 0), period);

        Assert.True(System.Math.Abs(v.X) < 1e-6, $"v.X should be 0, got {v.X}");
        Assert.True(v.Y > 0, $"v.Y should be positive (prograde), got {v.Y}");
        Assert.True(System.Math.Abs(v.Z) < 1e-6, $"v.Z should be 0, got {v.Z}");
    }

    /// <summary>
    /// ToInertial and FromInertial are inverses at all angles (regression for plan 059 sign flip).
    /// </summary>
    [Fact]
    public void ToInertial_FromInertial_round_trip_at_multiple_angles()
    {
        var v = new Vec3(100, 200, 300);
        foreach (var theta in new[] { 0.0, 0.5, 1.0, System.Math.PI / 4, System.Math.PI / 2, System.Math.PI })
        {
            var inertial = BodyFixedFrame.ToInertial(v, theta);
            var recovered = BodyFixedFrame.FromInertial(inertial, theta);
            Assert.True((recovered - v).Magnitude < 1e-9,
                $"round-trip failed at θ={theta}: {recovered} vs {v}");
        }
    }
}
