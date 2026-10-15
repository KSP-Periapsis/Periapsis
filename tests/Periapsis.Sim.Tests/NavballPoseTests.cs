// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>Hand-value cases for the navball display rule (plan 266). Display frame: +X right, +Y up, +Z toward the viewer.</summary>
public class NavballPoseTests
{
    private const double Tol = 1e-9;

    private static NavballPose.NavballOrientation Orient(Vec3 forward, Vec3 up)
    {
        Assert.True(NavballPose.TryOrientation(forward, up, out var o));
        return o;
    }

    private static void AssertVec(Vec3 expected, Vec3 actual, string what)
    {
        Assert.True(System.Math.Abs(expected.X - actual.X) < Tol && System.Math.Abs(expected.Y - actual.Y) < Tol
            && System.Math.Abs(expected.Z - actual.Z) < Tol, $"{what}: expected {expected}, got {actual}");
    }

    private static NavReferenceFrame CircularOrbitFrame() =>
        NavReference.Compute(new Vec3(7e6, 0, 0), new Vec3(0, 7500, 0), Quat.Identity, FlightViewMode.Orbit);

    [Fact]
    public void Nose_on_prograde_puts_prograde_at_centre_and_retrograde_behind()
    {
        var frame = CircularOrbitFrame();
        var prograde = NavReference.ToFrameLocal(frame.Prograde, frame.Right, frame.Up, frame.Forward);
        var radial = NavReference.ToFrameLocal(frame.RadialOut, frame.Right, frame.Up, frame.Forward);
        var o = Orient(prograde, radial);

        AssertVec(new Vec3(0, 0, 1), NavballPose.MarkerDirection(o, frame, frame.Prograde), "prograde");
        AssertVec(new Vec3(0, 0, -1), NavballPose.MarkerDirection(o, frame, frame.Retrograde), "retrograde antipodal");
        Assert.True(NavballPose.IsFrontHemisphere(NavballPose.MarkerDirection(o, frame, frame.Prograde)));
        Assert.False(NavballPose.IsFrontHemisphere(NavballPose.MarkerDirection(o, frame, frame.Retrograde)));
        // Radial out is the craft's up: top of the ball. Normal is 90 degrees out of the plane: to the side.
        AssertVec(new Vec3(0, 1, 0), NavballPose.MarkerDirection(o, frame, frame.RadialOut), "radial out above");
        var normal = NavballPose.MarkerDirection(o, frame, frame.Normal);
        Assert.True(System.Math.Abs(normal.Z) < Tol && System.Math.Abs(System.Math.Abs(normal.X) - 1.0) < Tol, $"normal on the horizon line, got {normal}");
    }

    [Fact]
    public void Nose_radial_out_centres_radial_and_puts_prograde_ninety_degrees_off()
    {
        var frame = CircularOrbitFrame();
        var prograde = NavReference.ToFrameLocal(frame.Prograde, frame.Right, frame.Up, frame.Forward);
        var radial = NavReference.ToFrameLocal(frame.RadialOut, frame.Right, frame.Up, frame.Forward);
        var o = Orient(radial, prograde);

        AssertVec(new Vec3(0, 0, 1), NavballPose.MarkerDirection(o, frame, frame.RadialOut), "radial out");
        var p = NavballPose.MarkerDirection(o, frame, frame.Prograde);
        Assert.True(System.Math.Abs(p.Z) < Tol, $"prograde 90 deg off, got {p}");
        AssertVec(new Vec3(0, 1, 0), p, "prograde is the craft's up here");
    }

    [Fact]
    public void Level_flight_east_shows_heading_090_and_puts_north_on_the_left()
    {
        // Frame-local axes: x right (east), y up, z forward (north).
        var o = Orient(new Vec3(1, 0, 0), new Vec3(0, 1, 0));
        AssertVec(new Vec3(1, 0, 0), NavballPose.DirectionUnderReticle(o), "under the reticle");
        Assert.True(System.Math.Abs(NavballPose.HeadingOf(NavballPose.DirectionUnderReticle(o)) - 90.0) < 1e-9);
        AssertVec(new Vec3(-1, 0, 0), NavballPose.ToDisplay(o, new Vec3(0, 0, 1)), "north to the left when facing east");
        AssertVec(new Vec3(0, 1, 0), NavballPose.ToDisplay(o, new Vec3(0, 1, 0)), "zenith on top");
        AssertVec(new Vec3(0, 0, 1), NavballPose.ToDisplay(o, new Vec3(1, 0, 0)), "east at the centre");
    }

    [Fact]
    public void Level_flight_west_mirrors_east_so_a_flipped_ball_is_caught()
    {
        var o = Orient(new Vec3(-1, 0, 0), new Vec3(0, 1, 0));
        Assert.True(System.Math.Abs(NavballPose.HeadingOf(NavballPose.DirectionUnderReticle(o)) - 270.0) < 1e-9);
        AssertVec(new Vec3(1, 0, 0), NavballPose.ToDisplay(o, new Vec3(0, 0, 1)), "north to the right when facing west");
        AssertVec(new Vec3(0, 0, -1), NavballPose.ToDisplay(o, new Vec3(1, 0, 0)), "east behind");
    }

    [Fact]
    public void Heading_under_reticle_matches_HeadingPitchRoll()
    {
        var f = new Vec3(0.5, 0.3, 0.8).Normalized;
        var u = new Vec3(0, 1, 0);
        var o = Orient(f, u);
        var right = Vec3.Cross(u, f).Normalized;
        var angles = NavReference.HeadingPitchRoll(f, right, Vec3.Cross(f, right), new Vec3(0, 0, 1), new Vec3(1, 0, 0), new Vec3(0, 1, 0));
        Assert.True(System.Math.Abs(NavballPose.HeadingOf(NavballPose.DirectionUnderReticle(o)) - angles.HeadingDegrees) < 1e-9);
    }

    [Fact]
    public void Nose_up_on_the_pad_shows_the_zenith_at_the_centre()
    {
        var o = Orient(new Vec3(0, 1, 0), new Vec3(0, 0, -1));
        AssertVec(new Vec3(0, 0, 1), NavballPose.ToDisplay(o, new Vec3(0, 1, 0)), "zenith under the reticle");
    }

    [Fact]
    public void Orientation_is_a_proper_rotation()
    {
        var o = Orient(new Vec3(0.2, 0.6, -0.4), new Vec3(0.1, 0.3, 0.9));
        Assert.True(System.Math.Abs(Vec3.Dot(o.RowX, Vec3.Cross(o.RowY, o.RowZ)) - 1.0) < Tol, "determinant +1");
        Assert.True(System.Math.Abs(o.RowX.Magnitude - 1) < Tol && System.Math.Abs(o.RowY.Magnitude - 1) < Tol && System.Math.Abs(o.RowZ.Magnitude - 1) < Tol);
    }

    [Fact]
    public void Degenerate_attitude_is_refused()
    {
        Assert.False(NavballPose.TryOrientation(Vec3.Zero, new Vec3(0, 1, 0), out _));
        Assert.False(NavballPose.TryOrientation(new Vec3(0, 1, 0), new Vec3(0, 2, 0), out _));
    }

    [Fact]
    public void Undefined_target_and_manoeuvre_directions_are_not_drawn()
    {
        Assert.False(NavballPose.IsDefined(null));
        Assert.True(NavballPose.IsDefined(new Vec3(1, 0, 0)));
    }
}
