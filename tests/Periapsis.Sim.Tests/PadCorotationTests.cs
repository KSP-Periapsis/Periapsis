// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// A craft sitting on the pad must be carried along by the rotating body, not left behind by it.
/// <para>
/// Prompted by a player question — "when we launch it seems we are drifting to the side, is this the
/// planet rotation speed that is not applied to the craft at launch?" — which nothing in the suite
/// could answer. The spawn, the pinning, the pad's rendering and the atmosphere all handle body
/// rotation, and each was individually correct on inspection, but no test asserted the property
/// they have to agree on: <b>a craft at rest on the pad is moving at the surface's speed in
/// inertial terms, and at zero relative to the ground.</b> Getting that wrong would put a
/// stationary craft 175 m/s out at the equator, which is exactly what "drifting to the side" would
/// look like.
/// </para>
/// </summary>
public sealed class PadCorotationTests
{
    /// <summary>
    /// A home-like body that ACTUALLY ROTATES. <c>TestCraftHelper.TestBodiesText</c> declares no
    /// <c>rotPeriod</c>, so every pad-spawn test in the suite has been running on a planet that
    /// stands still — which is precisely why none of them could ever have caught a co-rotation
    /// error, and worth recording as the blind spot it is. The period is the stock home body's.
    /// </summary>
    private const string RotatingBodyText = """
        BODY
        {
            id = 2
            name = Earth
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 0
            rotPeriod = 21549.425
        }
        """;

    private static FlightHudSnapshot PadSnapshot()
    {
        var session = TestCraftHelper.CreateSession(
            spawnOnPad: true, bodyId: 2, bodiesConfigText: RotatingBodyText);
        var snapshot = session.BuildFlightHudSnapshot();
        Assert.NotNull(snapshot);
        return snapshot.Value;
    }

    [Fact]
    public void Surface_velocity_is_the_exact_derivative_of_the_body_fixed_to_inertial_rotation()
    {
        // The invariant the whole co-rotation chain rests on, and the one a sign error breaks: the
        // velocity handed to a resting craft must be the time-derivative of where the ground point
        // it is standing on is going. If these disagree in sign, a craft pinned to the pad is given
        // a velocity pointing the wrong way round the planet and drifts at TWICE the surface speed.
        //
        // Checked by finite difference against ToInertial, which is independent of SurfaceVelocity's
        // own algebra.
        const double period = 21_549.425;          // a stock home-body rotation period
        const double radius = 600_000.0;
        const double dt = 1e-3;

        var bodyFixed = new Vec3(radius, 0, 0);    // equator, longitude zero
        var thetaA = 2.0 * System.Math.PI * 1_000.0 / period;
        var thetaB = 2.0 * System.Math.PI * (1_000.0 + dt) / period;

        var a = BodyFixedFrame.ToInertial(bodyFixed, thetaA);
        var b = BodyFixedFrame.ToInertial(bodyFixed, thetaB);
        var finiteDifference = (b - a) / dt;

        var analytic = BodyFixedFrame.SurfaceVelocity(a, period);

        Assert.True(
            (finiteDifference - analytic).Magnitude < 1e-3,
            $"surface velocity {analytic} disagrees with the measured motion of the ground point " +
            $"{finiteDifference}. A craft resting on the pad would be given the wrong velocity, and " +
            "an inverted sign would make it drift at twice the surface speed.");

        // And the magnitude is the figure the equator actually moves at: 2*pi*R/T.
        var expectedSpeed = 2.0 * System.Math.PI * radius / period;
        Assert.True(
            System.Math.Abs(analytic.Magnitude - expectedSpeed) < 1e-6,
            $"equatorial surface speed came out {analytic.Magnitude:F3} m/s against the " +
            $"{expectedSpeed:F3} m/s that 2*pi*R/T gives.");
    }

    [Fact]
    public void A_craft_spawned_on_the_pad_is_stationary_relative_to_the_ground()
    {
        // The player-visible property, on a real session spawn rather than on the frame maths.
        var s = PadSnapshot();

        Assert.True(
            s.SurfaceSpeedMetresPerSecond < 1.0,
            $"a craft parked on the pad reads {s.SurfaceSpeedMetresPerSecond:F1} m/s relative to the " +
            "surface. It should be standing still on the ground: a figure near the body's rotation " +
            "speed means co-rotation is not being applied at spawn.");
    }

    [Fact]
    public void That_stationary_craft_is_nevertheless_moving_in_inertial_terms()
    {
        // The converse, and the reason the first assertion is not vacuous: a craft given zero
        // velocity in BOTH frames would also pass a naive "surface speed is zero" check while
        // being wrong. On a rotating body the two speeds cannot both be zero.
        var s = PadSnapshot();

        Assert.True(
            s.OrbitalSpeedMetresPerSecond > 1.0,
            $"orbital speed on the pad reads {s.OrbitalSpeedMetresPerSecond:F1} m/s. A craft resting " +
            "on a rotating body is carried around with it, so its inertial speed is the surface's " +
            "speed, not zero — if this is zero the body is not rotating in this fixture at all and " +
            "the sibling assertion proves nothing.");

        // The two must differ by the surface speed, not merely both be non-zero.
        Assert.True(
            s.OrbitalSpeedMetresPerSecond - s.SurfaceSpeedMetresPerSecond > 1.0,
            $"orbital {s.OrbitalSpeedMetresPerSecond:F1} and surface {s.SurfaceSpeedMetresPerSecond:F1} " +
            "m/s are the same figure; the surface frame is not being subtracted.");
    }
}
