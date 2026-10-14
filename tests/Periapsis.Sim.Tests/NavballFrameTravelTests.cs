// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// The markers must travel across the ball as the orbit progresses.
/// <para>
/// The player's report: <i>"when we orbit the axis of where prograde is (and the others) should
/// rotate, it does not. Prograde should be along the orbit path and needs to be updated."</i>
/// </para>
/// <para>
/// The cause was <see cref="NavReference.Compute"/> building a different triad per view mode. In
/// Orbit view it used <c>up = radial, forward = prograde</c> — so prograde's frame-local coordinates
/// were the constant <c>(0, 0, 1)</c> and the marker was pinned to one painted spot on the ball
/// forever. Normal and radial were frame axes there too and equally stuck. The ball is now always the
/// local-horizon frame, with the view mode choosing only which velocity the markers derive from,
/// which is also what the reference instrument does.
/// </para>
/// </summary>
public sealed class NavballFrameTravelTests
{
    private const double Mu = 3.5316e12;
    private const double Radius = 600_000;
    private const double OrbitRadius = 700_000;

    /// <summary>
    /// Circular orbit at <paramref name="inclinationDegrees"/>, sampled at true anomaly
    /// <paramref name="angleDegrees"/>.
    /// <para>
    /// <b>Inclination is not decoration.</b> The first version of these tests used an equatorial
    /// orbit and the normal-marker assertion failed at 0.0 degrees of travel — correctly. On an
    /// equatorial orbit the orbit normal IS the body's pole, and the local-horizon frame takes its
    /// forward from that same pole, so normal genuinely sits on the frame's forward axis and cannot
    /// move. That is geometry, not the defect. Only an inclined orbit separates "normal is pinned
    /// because the frame is built around it" from "normal is pinned because it coincides with the
    /// pole".
    /// </para>
    /// </summary>
    private static (Vec3 Position, Vec3 Velocity) OrbitAt(
        double angleDegrees, double inclinationDegrees = 45.0)
    {
        var a = angleDegrees * System.Math.PI / 180.0;
        var i = inclinationDegrees * System.Math.PI / 180.0;
        var speed = System.Math.Sqrt(Mu / OrbitRadius);

        // In-plane basis for an orbit inclined about the X axis.
        var inPlaneX = new Vec3(1, 0, 0);
        var inPlaneY = new Vec3(0, System.Math.Cos(i), System.Math.Sin(i));

        var position = (inPlaneX * System.Math.Cos(a) + inPlaneY * System.Math.Sin(a)) * OrbitRadius;
        var velocity = (inPlaneX * -System.Math.Sin(a) + inPlaneY * System.Math.Cos(a)) * speed;
        return (position, velocity);
    }

    private static Vec3 ProgradeInFrame(double angleDegrees, FlightViewMode mode)
    {
        var (p, v) = OrbitAt(angleDegrees);
        var frame = NavReference.Compute(p, v, Quat.Identity, mode);
        return NavReference.ToFrameLocal(frame.Prograde, frame.Right, frame.Up, frame.Forward);
    }

    [Theory]
    [InlineData(FlightViewMode.Orbit)]
    [InlineData(FlightViewMode.Surface)]
    [InlineData(FlightViewMode.Docking)]
    public void Prograde_stays_put_on_the_ball_only_because_the_orbit_is_circular(FlightViewMode mode)
    {
        // On a CIRCULAR orbit prograde is always horizontal and always 90 degrees from radial, so its
        // frame-local direction is genuinely the same at every point — that is physics, not the bug.
        // What must NOT happen is prograde sitting at (0,0,1), the frame's own forward axis, which is
        // what a prograde-forward triad forces and what made every marker immovable.
        var atZero = ProgradeInFrame(0, mode);

        Assert.True(
            System.Math.Abs(atZero.Z - 1.0) > 1e-6 || System.Math.Abs(atZero.Y) > 1e-6,
            $"prograde's frame-local direction is {atZero} — the frame's own forward axis. The ball " +
            "is being built around prograde, so the marker can never move relative to the painting.");
    }

    [Theory]
    [InlineData(FlightViewMode.Orbit)]
    [InlineData(FlightViewMode.Surface)]
    public void Normal_travels_across_the_ball_as_the_orbit_progresses(FlightViewMode mode)
    {
        // The decisive one, and it needs no eccentricity: the orbit normal is FIXED in inertial space
        // for a fixed orbital plane, while the local horizon rotates all the way round. So the normal
        // marker must sweep across the ball. If it is a frame axis it cannot move at all.
        var samples = new[] { 0.0, 45.0, 90.0, 180.0, 270.0 };
        var first = (Vec3?)null;
        var maxSeparationDegrees = 0.0;

        foreach (var angle in samples)
        {
            var (p, v) = OrbitAt(angle);
            var frame = NavReference.Compute(p, v, Quat.Identity, mode);
            var local = NavReference.ToFrameLocal(frame.Normal, frame.Right, frame.Up, frame.Forward);

            first ??= local;
            var dot = System.Math.Max(-1.0, System.Math.Min(1.0, Vec3.Dot(first.Value, local)));
            var sep = System.Math.Acos(dot) * 180.0 / System.Math.PI;
            if (sep > maxSeparationDegrees)
                maxSeparationDegrees = sep;
        }

        Assert.True(
            maxSeparationDegrees > 80.0,
            $"the normal marker moved only {maxSeparationDegrees:F1} degrees on the ball over a full " +
            "orbit. It is fixed in inertial space while the local horizon turns underneath it, so it " +
            "must sweep right across the ball; barely moving means it is a frame axis.");
    }

    [Fact]
    public void Radial_out_sits_at_the_balls_up_pole()
    {
        // The one marker that legitimately does not move: radial out IS the frame's up. Asserted so
        // the fix cannot be "make everything move" — the frame still has to mean something.
        var (p, v) = OrbitAt(37.0);
        var frame = NavReference.Compute(p, v, Quat.Identity, FlightViewMode.Orbit);
        var local = NavReference.ToFrameLocal(frame.RadialOut, frame.Right, frame.Up, frame.Forward);

        Assert.True(
            System.Math.Abs(local.Y - 1.0) < 1e-9,
            $"radial out is at {local} in frame coordinates, not the up pole (0, 1, 0).");
    }

    [Theory]
    [InlineData(FlightViewMode.Orbit)]
    [InlineData(FlightViewMode.Surface)]
    public void A_craft_holding_a_fixed_inertial_attitude_sees_the_ball_turn_once_per_orbit(
        FlightViewMode mode)
    {
        // The property that decides whether a STATIC ball is correct or a bug, and it needs no
        // flight to check. The ball depicts the local-horizon frame as seen from the craft, so with
        // the craft's attitude fixed in inertial space the ball must rotate exactly as much as the
        // frame does: one full revolution per orbit.
        //
        // Reported as "the ball was static" while holding prograde — where static IS correct,
        // because the craft turns with the frame and their relative orientation never changes. This
        // pins the other case, so the two can never again be confused for one another.
        // The nose must lie IN the orbital plane for a full revolution to be the right expectation.
        // The first version of this test used Quat.Identity — nose at inertial +Z — which on a
        // 45-degree inclined orbit sits 45 degrees out of plane, so the nose traces a CONE against
        // the rotating frame and accumulates 180 degrees, not 360. That measured 180 was the
        // fixture's geometry, not a defect, and asserting 300+ on it would have condemned correct
        // code. Pointing the nose along the orbit's own in-plane X axis makes one revolution the
        // honest expectation.
        var fixedAttitude = Periapsis.Sim.Physics.FlightControls.LookRotation(
            new Vec3(1, 0, 0), new Vec3(0, 0, 1));
        var travelDegrees = 0.0;
        Vec3? previous = null;

        for (var angle = 0.0; angle <= 360.0; angle += 15.0)
        {
            var (p, v) = OrbitAt(angle);
            var frame = NavReference.Compute(p, v, fixedAttitude, mode);
            var forwardInFrame = NavReference.ToFrameLocal(
                frame.VesselForward, frame.Right, frame.Up, frame.Forward);

            if (previous is { } prev)
            {
                var dot = System.Math.Max(-1.0, System.Math.Min(1.0, Vec3.Dot(prev, forwardInFrame)));
                travelDegrees += System.Math.Acos(dot) * 180.0 / System.Math.PI;
            }

            previous = forwardInFrame;
        }

        // Summed step-by-step rather than measured end-to-start, so a full revolution reads as 360
        // and not as zero.
        Assert.True(
            travelDegrees > 300.0,
            $"over one orbit the craft's nose travelled only {travelDegrees:F0} degrees across the " +
            "ball while holding a fixed inertial attitude. The ball is not following the local " +
            "horizon, so it would sit static through an entire orbit.");
    }

    [Fact]
    public void Both_view_modes_draw_the_ball_in_the_same_frame()
    {
        // The mode toggle changes which velocity the markers use, never the ball's orientation. With
        // two triads, switching V rolled the whole instrument and heading/pitch changed meaning.
        var (p, v) = OrbitAt(123.0);
        var surface = NavReference.Compute(p, v, Quat.Identity, FlightViewMode.Surface);
        var orbit = NavReference.Compute(p, v, Quat.Identity, FlightViewMode.Orbit);

        Assert.True((surface.Up - orbit.Up).Magnitude < 1e-9, "the two views disagree about up.");
        Assert.True((surface.Forward - orbit.Forward).Magnitude < 1e-9, "the two views disagree about forward.");
        Assert.True((surface.Right - orbit.Right).Magnitude < 1e-9, "the two views disagree about right.");
    }
}
