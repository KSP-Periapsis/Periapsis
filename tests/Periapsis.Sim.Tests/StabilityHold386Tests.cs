// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 386, item 1: a direction hold moves the nose only (roll stays free), the new Up hold, the surface retrograde that swings to the vertical near touchdown, and the
/// switch to ordinary stability assist on touchdown. The resolver tests need nothing; the session tests use the synthetic legged lander of plan 068.
/// </summary>
public sealed class StabilityHold386Tests
{
    private readonly ITestOutputHelper _out;

    public StabilityHold386Tests(ITestOutputHelper output) => _out = output;

    private static NavReferenceFrame Frame(Vec3 prograde, Vec3 radialOut)
    {
        var normal = Vec3.Cross(radialOut, prograde).Normalized;
        return new NavReferenceFrame(
            Right: normal, Up: radialOut, Forward: prograde, Prograde: prograde, Retrograde: -prograde,
            RadialOut: radialOut, RadialIn: -radialOut, Normal: normal, AntiNormal: -normal,
            VesselForward: Vec3.UnitZ, TargetDirection: null, ManoeuvreDirection: null);
    }

    private static readonly Quat RolledAndPitched =
        Quat.FromAxisAngle(new Vec3(0, 0, 1), 1.1) * Quat.FromAxisAngle(new Vec3(1, 0, 0), 0.4);

    [Theory]
    [InlineData(StabilityHoldMode.Prograde)]
    [InlineData(StabilityHoldMode.Retrograde)]
    [InlineData(StabilityHoldMode.Normal)]
    [InlineData(StabilityHoldMode.AntiNormal)]
    [InlineData(StabilityHoldMode.RadialOut)]
    [InlineData(StabilityHoldMode.RadialIn)]
    [InlineData(StabilityHoldMode.Up)]
    public void Every_direction_mode_points_the_nose_and_leaves_the_roll_about_it_alone(StabilityHoldMode mode)
    {
        var frame = Frame(new Vec3(0.6, 0.0, 0.8), new Vec3(0, 1, 0));
        var hold = StabilityHold.TryResolve(mode, frame, true, true, RolledAndPitched);
        Assert.NotNull(hold);
        var expectedNose = mode switch
        {
            StabilityHoldMode.Prograde => frame.Prograde,
            StabilityHoldMode.Retrograde => frame.Retrograde,
            StabilityHoldMode.Normal => frame.Normal,
            StabilityHoldMode.AntiNormal => frame.AntiNormal,
            StabilityHoldMode.RadialIn => frame.RadialIn,
            _ => frame.RadialOut,
        };
        Assert.True(Vec3.Dot(hold!.Value.Rotate(Vec3.UnitZ), expectedNose) > 1 - 1e-9, "the nose points along the direction");
        // The turn from the old attitude to the new one is the shortest arc: it has no part about the old nose.
        var oldNose = RolledAndPitched.Rotate(Vec3.UnitZ);
        var turn = (hold.Value * RolledAndPitched.Inverse).Normalized;
        Assert.True(System.Math.Abs(Vec3.Dot(new Vec3(turn.X, turn.Y, turn.Z), oldNose)) < 1e-9, "no turn about the old nose: the roll is unchanged");
    }

    [Fact]
    public void Up_needs_no_orbital_basis_and_no_speed()
    {
        var frame = Frame(Vec3.UnitZ, new Vec3(0, 1, 0));
        Assert.NotNull(StabilityHold.TryResolve(StabilityHoldMode.Up, frame, orbitalBasisDefined: false, progradeDefined: false, Quat.Identity));
        Assert.Null(StabilityHold.TryResolve(StabilityHoldMode.RadialOut, frame, orbitalBasisDefined: false, progradeDefined: false, Quat.Identity));
    }

    [Fact]
    public void The_up_blend_is_one_at_one_metre_per_second_zero_at_three_and_smooth_between()
    {
        Assert.Equal(1.0, StabilityHold.LandingUpBlend(0.0));
        Assert.Equal(1.0, StabilityHold.LandingUpBlend(1.0));
        Assert.Equal(0.0, StabilityHold.LandingUpBlend(3.0));
        Assert.Equal(0.0, StabilityHold.LandingUpBlend(40.0));
        Assert.Equal(0.5, StabilityHold.LandingUpBlend(2.0), 9);
        var previous = 1.0;
        for (var v = 1.0; v <= 3.0; v += 0.05)
        {
            var b = StabilityHold.LandingUpBlend(v);
            Assert.True(b <= previous + 1e-12, $"the blend must fall as the speed rises ({v:F2} m/s)");
            previous = b;
        }
    }

    [Fact]
    public void Surface_retrograde_swings_to_the_vertical_below_three_metres_per_second_and_back_above_it()
    {
        // Retrograde lies 60 degrees from the vertical, so the blend is visible.
        var up = new Vec3(0, 1, 0);
        var retro = new Vec3(System.Math.Sin(System.Math.PI / 3), System.Math.Cos(System.Math.PI / 3), 0);
        var frame = Frame(-retro, up);

        double AngleToUp(double speed, bool progradeDefined = true)
        {
            var hold = StabilityHold.TryResolve(StabilityHoldMode.Retrograde, frame, true, progradeDefined, Quat.Identity, surfaceSpeed: speed, landingBlend: true);
            Assert.NotNull(hold);
            return System.Math.Acos(System.Math.Clamp(Vec3.Dot(hold!.Value.Rotate(Vec3.UnitZ), up), -1, 1));
        }

        Assert.Equal(System.Math.PI / 3, AngleToUp(5.0), 6);          // fast: plain retrograde
        Assert.Equal(System.Math.PI / 3, AngleToUp(3.0), 6);          // at three: still plain
        var mid = AngleToUp(2.0);                                       // halfway: between the two
        Assert.InRange(mid, 0.05, System.Math.PI / 3 - 0.05);
        Assert.Equal(0.0, AngleToUp(1.0), 6);                          // at one: the vertical
        Assert.Equal(0.0, AngleToUp(0.02, progradeDefined: false), 6); // no real velocity at all: the vertical, not a decline
        // Monotone on the way down, so the nose never swings the wrong way.
        var last = double.MaxValue;
        for (var v = 3.0; v >= 0.5; v -= 0.1)
        {
            var a = AngleToUp(v);
            Assert.True(a <= last + 1e-9, $"the nose must move steadily toward the vertical ({v:F1} m/s)");
            last = a;
        }
    }

    [Fact]
    public void The_blend_is_off_in_the_orbit_views()
    {
        var up = new Vec3(0, 1, 0);
        var retro = new Vec3(1, 0, 0);
        var frame = Frame(-retro, up);
        var hold = StabilityHold.TryResolve(StabilityHoldMode.Retrograde, frame, true, true, Quat.Identity, surfaceSpeed: 0.5, landingBlend: false);
        Assert.True(Vec3.Dot(hold!.Value.Rotate(Vec3.UnitZ), retro) > 1 - 1e-9);
    }

    private static DemoFreePlaySession Lander(double height, double verticalSpeed, double mu, double tiltDegrees)
    {
        var session = GroundContactSessionTests.CreateLander(height, verticalSpeed, mu);
        // Up is +X; the craft stands with its nose along it. Tilt it about the body's Z axis.
        var upright = Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2);
        session.SetPrimaryAttitude((Quat.FromAxisAngle(Vec3.UnitZ, tiltDegrees * System.Math.PI / 180.0) * upright).Normalized);
        return session;
    }

    private static double TiltDegrees(DemoFreePlaySession session)
    {
        session.TryPrimaryPhys(out var phys, out _);
        var nose = session.ControlAttitude.Rotate(Vec3.UnitZ).Normalized;
        return System.Math.Acos(System.Math.Clamp(Vec3.Dot(nose, phys.Position.Normalized), -1, 1)) * 180.0 / System.Math.PI;
    }

    /// <summary>A slow fall (a small body, 0.6 m/s squared) onto the legs with surface retrograde held, the craft 20 degrees off the vertical at first: it straightens as the speed drops through three and one, lands upright, and the hold has become plain stability assist.</summary>
    [Fact]
    public void A_descent_with_retrograde_hold_lands_upright_and_the_hold_becomes_stability_assist()
    {
        var session = Lander(height: 14.0, verticalSpeed: 0.0, mu: 2.16e11, tiltDegrees: 20.0);
        session.StabilityAssistEnabled = true;
        session.SasRuleEnforced = false;
        session.StabilityHoldMode = StabilityHoldMode.Retrograde;
        var maxTiltAfterSettling = 0.0;
        var switchedAt = -1.0;
        var t = 0.0;
        for (var i = 0; i < 60 * 14; i++)
        {
            session.Step(1.0 / 60.0);
            t += 1.0 / 60.0;
            if (switchedAt < 0 && session.StabilityHoldMode == StabilityHoldMode.Current)
                switchedAt = t;
            if (t > 4.0)
                maxTiltAfterSettling = System.Math.Max(maxTiltAfterSettling, TiltDegrees(session));
        }
        _out.WriteLine($"landed {session.IsLanded}, crashed {session.IsCrashed}, hold {session.StabilityHoldMode}, switched at {switchedAt:F2} s, final tilt {TiltDegrees(session):F2}, largest tilt after 4 s {maxTiltAfterSettling:F2}");
        Assert.False(session.IsCrashed);
        Assert.True(session.IsLanded);
        Assert.Equal(StabilityHoldMode.Current, session.StabilityHoldMode);
        Assert.True(switchedAt > 0, "the touchdown switched the hold");
        Assert.True(session.StabilityAssistEnabled, "assist stays on");
        Assert.True(maxTiltAfterSettling < 6.0, $"the lander stayed upright; largest tilt {maxTiltAfterSettling:F2} degrees");
    }

    [Fact]
    public void A_craft_that_sits_on_the_ground_keeps_the_mode_chosen_there()
    {
        var session = GroundContactSessionTests.CreateLander();
        session.StabilityAssistEnabled = true;
        session.SasRuleEnforced = false;
        for (var i = 0; i < 60; i++)
            session.Step(1.0 / 60.0);
        session.StabilityHoldMode = StabilityHoldMode.Up;
        for (var i = 0; i < 120; i++)
            session.Step(1.0 / 60.0);
        Assert.Equal(StabilityHoldMode.Up, session.StabilityHoldMode);
    }

    /// <summary>In free space, holding prograde with a roll the craft already has: the nose goes to prograde, the roll stays, and the roll key still turns the craft about the nose while the nose stays put.</summary>
    [Fact]
    public void A_direction_hold_keeps_the_roll_and_the_roll_keys_still_roll()
    {
        var session = GroundContactSessionTests.CreateLander(heightAboveSurface: 200_000.0, verticalSpeed: 0.0);
        session.TryPrimaryPhys(out var phys, out var body);
        var tangential = new Vec3(0, 1, 0);
        var speed = System.Math.Sqrt(body.Mu / phys.Position.Magnitude);
        session.SetPrimaryPhysics(phys with { Velocity = tangential * speed });
        // Nose 40 degrees off the velocity, and a roll of its own.
        var q = Quat.FromAxisAngle(Vec3.UnitX, 0.7) * Quat.FromAxisAngle(Vec3.UnitZ, 0.9);
        session.SetPrimaryAttitude(q.Normalized);
        session.StabilityAssistEnabled = true;
        session.SasRuleEnforced = false;
        session.StabilityHoldMode = StabilityHoldMode.Prograde;
        var startNose = session.ControlAttitude.Rotate(Vec3.UnitZ);
        var expected = StabilityHold.PointNoseAt(tangential, session.ControlAttitude);
        var expectedUp = expected.Rotate(Vec3.UnitY);

        for (var i = 0; i < 60 * 20; i++)
            session.Step(1.0 / 60.0);
        var nose = session.ControlAttitude.Rotate(Vec3.UnitZ);
        var up = session.ControlAttitude.Rotate(Vec3.UnitY);
        _out.WriteLine($"nose to prograde {System.Math.Acos(System.Math.Clamp(Vec3.Dot(nose, tangential), -1, 1)) * 57.2958:F2} deg; roll error vs the shortest-arc attitude {System.Math.Acos(System.Math.Clamp(Vec3.Dot(up, expectedUp), -1, 1)) * 57.2958:F2} deg (start nose off {System.Math.Acos(System.Math.Clamp(Vec3.Dot(startNose, tangential), -1, 1)) * 57.2958:F1})");
        Assert.True(Vec3.Dot(nose, tangential) > System.Math.Cos(3.0 * System.Math.PI / 180.0), "the nose settles on prograde");
        Assert.True(Vec3.Dot(up, expectedUp) > System.Math.Cos(8.0 * System.Math.PI / 180.0), "the roll about the nose stayed where it was");

        // The roll key: the nose holds, the craft turns about it.
        for (var i = 0; i < 60 * 6; i++)
        {
            session.SetControls(session.CurrentControls with { RollRate = 1.0 });
            session.Step(1.0 / 60.0);
        }
        session.SetControls(session.CurrentControls with { RollRate = 0.0 });
        var noseAfter = session.ControlAttitude.Rotate(Vec3.UnitZ);
        var upAfter = session.ControlAttitude.Rotate(Vec3.UnitY);
        _out.WriteLine($"after the roll key: nose to prograde {System.Math.Acos(System.Math.Clamp(Vec3.Dot(noseAfter, tangential), -1, 1)) * 57.2958:F2} deg; up turned {System.Math.Acos(System.Math.Clamp(Vec3.Dot(upAfter, up), -1, 1)) * 57.2958:F1} deg");
        Assert.True(Vec3.Dot(noseAfter, tangential) > System.Math.Cos(5.0 * System.Math.PI / 180.0), "the nose stays on prograde while rolling");
        Assert.True(Vec3.Dot(upAfter, up) < System.Math.Cos(20.0 * System.Math.PI / 180.0), "the roll key turned the craft about the nose");
    }
}
