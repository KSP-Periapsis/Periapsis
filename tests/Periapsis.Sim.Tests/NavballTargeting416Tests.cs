// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 414: the navball markers and the SAS holds over a transfer arc (item 1), and targeting (item 2).</summary>
public sealed class NavballTargeting414Tests
{
    private const double Mu = 3.5316e12;
    private const double R = 600_000;

    private readonly ITestOutputHelper _out;

    public NavballTargeting414Tests(ITestOutputHelper output) => _out = output;

    /// <summary>A home body that spins (a 6 h day), so the surface frame differs from the orbit frame.</summary>
    internal const string SpinningBodyText = """
        BODY
        {
            id = 2
            name = Earth
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 0
            rotPeriod = 21600
        }
        """;

    internal static DemoFreePlaySession Session() =>
        TestCraftHelper.CreateSession(bodyId: 2, bodiesConfigText: SpinningBodyText);

    /// <summary>The state on a transfer ellipse (100 km periapsis, apoapsis at the far moon's distance) at radius <paramref name="radius"/>, outbound, with the speed scaled by <paramref name="speedScale"/> (a retrograde burn is a scale under 1).</summary>
    internal static StateVector TransferState(double radius, double speedScale, double inclination = 0.0)
    {
        var rp = R + 100_000;
        var ra = 12_000_000.0;
        var a = 0.5 * (rp + ra);
        var speed = System.Math.Sqrt(Mu * (2.0 / radius - 1.0 / a)) * speedScale;
        // Flight path angle from the angular momentum of the unscaled ellipse (outbound).
        var h = System.Math.Sqrt(Mu * a * (1.0 - ((ra - rp) / (ra + rp)) * ((ra - rp) / (ra + rp))));
        var cosGamma = System.Math.Clamp(h / (radius * System.Math.Sqrt(Mu * (2.0 / radius - 1.0 / a))), -1.0, 1.0);
        var gamma = System.Math.Acos(cosGamma);
        var pos = new Vec3(radius, 0, 0);
        var vel = new Vec3(speed * System.Math.Sin(gamma), speed * System.Math.Cos(gamma) * System.Math.Cos(inclination), speed * System.Math.Cos(gamma) * System.Math.Sin(inclination));
        return new StateVector(pos, vel);
    }

    private static double PeriapsisAltitude(StateVector s)
    {
        var el = TwoBody.ElementsFromState(Mu, s);
        return TwoBody.PeriapsisRadius(el.SemiMajorAxis, el.Eccentricity) - R;
    }

    private static void Near(Vec3 expected, Vec3 actual, string what)
    {
        var angle = System.Math.Acos(System.Math.Clamp(Vec3.Dot(expected.Normalized, actual.Normalized), -1.0, 1.0)) * 180.0 / System.Math.PI;
        Assert.True(angle < 0.01, $"{what}: {angle:F3} deg off");
    }

    [Fact]
    public void Retrograde_marker_stays_retrograde_across_the_periapsis_crossing_far_from_the_body()
    {
        var session = Session();
        var worst = 0.0;
        var flips = 0;
        // Halfway out (radius 6,000 km), burning retrograde: the periapsis falls through the 70 km line and the view mode (Auto) must not change what the markers point along.
        for (var scale = 1.0; scale > 0.80; scale -= 0.0025)
        {
            var state = TransferState(6_000_000, scale);
            session.SetPrimaryPhysics(new PhysicsState(2, state.Position, state.Velocity, session.UniversalTime, 5_000.0));
            var hud = session.BuildFlightHudSnapshot()!.Value;
            var frame = hud.NavReference;
            var angle = System.Math.Acos(System.Math.Clamp(Vec3.Dot(frame.Retrograde, -state.Velocity.Normalized), -1.0, 1.0)) * 180.0 / System.Math.PI;
            worst = System.Math.Max(worst, angle);
            if (angle > 0.01)
                flips++;
        }
        _out.WriteLine($"worst retrograde error {worst:F2} deg, {flips} samples off");
        Assert.True(worst < 0.01, $"retrograde marker was {worst:F2} deg off the velocity in {flips} samples");
    }

    private static double AngleDeg(Vec3 a, Vec3 b) =>
        System.Math.Acos(System.Math.Clamp(Vec3.Dot(a.Normalized, b.Normalized), -1.0, 1.0)) * 180.0 / System.Math.PI;

    private static Vec3 Nose(Quat q) => q.Rotate(Vec3.UnitZ).Normalized;

    /// <summary>The state at radius <paramref name="radius"/> on the transfer ellipse, outbound or inbound, in a plane inclined 25 degrees.</summary>
    private static StateVector Arc(double radius, bool inbound, double scale)
    {
        var s = TransferState(radius, scale, 25.0 * System.Math.PI / 180.0);
        if (!inbound)
            return s;
        // Mirror the radial part of the velocity: the same radius, coming back in.
        var radial = s.Position.Normalized;
        var vr = Vec3.Dot(s.Velocity, radial);
        return new StateVector(s.Position, s.Velocity - radial * (2.0 * vr));
    }

    [Fact]
    public void The_surface_frame_is_chosen_only_below_four_space_lines_whatever_the_periapsis()
    {
        var home = new Periapsis.Sim.Bodies.BodyRecord(2, Mu, 8.4e7, ParentId: 1, EquatorialRadius: R);
        var moon = new Periapsis.Sim.Bodies.BodyRecord(3, 6.5e10, 2e6, ParentId: 2, EquatorialRadius: 200_000);
        Assert.Equal(280_000.0, Periapsis.Sim.Bodies.SpaceBoundary.SurfaceFrameCeilingMetres(home), 6);
        Assert.Equal(80_000.0, Periapsis.Sim.Bodies.SpaceBoundary.SurfaceFrameCeilingMetres(moon), 6);

        // A suborbital arc (periapsis far under the surface), at several heights: the ascent keeps the surface frame up to the ceiling and not past it.
        StateVector Suborbital(Periapsis.Sim.Bodies.BodyRecord body, double altitude)
        {
            var radius = body.EquatorialRadius!.Value + altitude;
            var speed = 0.5 * System.Math.Sqrt(body.Mu / radius);
            return new StateVector(new Vec3(radius, 0, 0), new Vec3(speed * 0.3, speed * 0.95, 0));
        }
        Assert.True(Periapsis.Sim.Bodies.SpaceBoundary.UseRadialCameraUp(home, Suborbital(home, 20_000), false));
        Assert.True(Periapsis.Sim.Bodies.SpaceBoundary.UseRadialCameraUp(home, Suborbital(home, 150_000), false));
        Assert.True(Periapsis.Sim.Bodies.SpaceBoundary.UseRadialCameraUp(home, Suborbital(home, 279_000), false));
        Assert.False(Periapsis.Sim.Bodies.SpaceBoundary.UseRadialCameraUp(home, Suborbital(home, 281_000), false));
        Assert.False(Periapsis.Sim.Bodies.SpaceBoundary.UseRadialCameraUp(home, Suborbital(home, 6_000_000), false));
        Assert.True(Periapsis.Sim.Bodies.SpaceBoundary.UseRadialCameraUp(moon, Suborbital(moon, 79_000), false));
        Assert.False(Periapsis.Sim.Bodies.SpaceBoundary.UseRadialCameraUp(moon, Suborbital(moon, 81_000), false));
        // Landed or crashed is the surface frame at any height the record says.
        Assert.True(Periapsis.Sim.Bodies.SpaceBoundary.UseRadialCameraUp(home, Suborbital(home, 6_000_000), landedOrCrashed: true));
        // A locked Surface mode is the player's own choice, far out too.
        var session = Session();
        var state = TransferState(6_000_000, 0.9);
        session.SetPrimaryPhysics(new PhysicsState(2, state.Position, state.Velocity, session.UniversalTime, 5_000.0));
        session.SetViewMode(FlightViewMode.Surface);
        Assert.Equal(FlightViewMode.Surface, session.EffectiveViewMode);
        session.SetViewMode(FlightViewMode.Auto);
        Assert.Equal(FlightViewMode.Orbit, session.EffectiveViewMode);
    }

    [Fact]
    public void Every_marker_and_hold_matches_the_state_vector_over_the_whole_transfer_arc()
    {
        var session = Session();
        var checkedStates = 0;
        var worst = 0.0;
        foreach (var scale in new[] { 1.0, 0.93 })
        {
            foreach (var inbound in new[] { false, true })
            {
                for (var radius = 700_000.0; radius < 11_900_000.0; radius += 350_000.0)
                {
                    // A retrograde-burnt state near the body is legitimately in the surface frame (periapsis under the line and low): the arc test starts above its ceiling.
                    if (scale < 1.0 && radius < 1_000_000.0)
                        continue;
                    var state = Arc(radius, inbound, scale);
                    session.SetPrimaryPhysics(new PhysicsState(2, state.Position, state.Velocity, session.UniversalTime, 5_000.0));
                    var hud = session.BuildFlightHudSnapshot()!.Value;
                    var f = hud.NavReference;
                    Assert.Equal(FlightViewMode.Orbit, hud.EffectiveViewMode);

                    var v = state.Velocity.Normalized;
                    var r = state.Position.Normalized;
                    var h = Vec3.Cross(state.Position, state.Velocity).Normalized;
                    var errors = new[]
                    {
                        AngleDeg(f.Prograde, v), AngleDeg(f.Retrograde, -v),
                        AngleDeg(f.Normal, h), AngleDeg(f.AntiNormal, -h),
                        AngleDeg(f.RadialOut, r), AngleDeg(f.RadialIn, -r),
                    };
                    foreach (var e in errors)
                        worst = System.Math.Max(worst, e);
                    Assert.True(errors.Max() < 1e-3, $"r={radius} scale={scale} inbound={inbound}: markers {string.Join(", ", errors.Select(e => e.ToString("F6")))} deg off");

                    // The holds resolve to the marker they are named after, nose-wise.
                    var orientation = new Quat(0, 0, 0, 1);
                    var basis = NavReference.OrbitalBasisDefined(state.Position, state.Velocity);
                    var progradeDefined = NavReference.ProgradeDefined(state.Position, state.Velocity, FlightViewMode.Orbit, 21600.0);
                    foreach (var (mode, expected) in new[]
                    {
                        (StabilityHoldMode.Prograde, v), (StabilityHoldMode.Retrograde, -v),
                        (StabilityHoldMode.Normal, h), (StabilityHoldMode.AntiNormal, -h),
                        (StabilityHoldMode.RadialOut, r), (StabilityHoldMode.RadialIn, -r),
                    })
                    {
                        var hold = StabilityHold.TryResolve(mode, f, basis, progradeDefined, orientation);
                        Assert.NotNull(hold);
                        var off = AngleDeg(Nose(hold!.Value), expected);
                        worst = System.Math.Max(worst, off);
                        Assert.True(off < 1e-3, $"r={radius} {mode}: nose {off:F6} deg off");
                    }
                    checkedStates++;
                }
            }
        }
        _out.WriteLine($"{checkedStates} states, worst marker or hold error {worst:E2} deg");
        Assert.True(checkedStates > 70);
    }

    [Fact]
    public void The_manoeuvre_marker_is_the_nodes_burn_in_its_own_basis_over_the_arc()
    {
        var session = Session();
        foreach (var radius in new[] { 1_500_000.0, 6_000_000.0, 10_500_000.0 })
        {
            var state = Arc(radius, false, 1.0);
            session.SetPrimaryPhysics(new PhysicsState(2, state.Position, state.Velocity, session.UniversalTime, 5_000.0));
            while (session.ManoeuvrePlan.Count > 0)
                session.ManoeuvrePlan.RemoveSelected();
            var vessel = session.World.Vessels[0].Vessel;
            Assert.True(session.ManoeuvrePlan.TryAddNode(session.UniversalTime, 120.0, 40.0, -30.0, session.UniversalTime, vessel.Elements, out var why), why);
            var hud = session.BuildFlightHudSnapshot()!.Value;
            var expected = OrbitalBasis.FromState(state.Position, state.Velocity).ToInertial(120.0, 40.0, -30.0);
            Assert.NotNull(hud.NavReference.ManoeuvreDirection);
            var off = AngleDeg(hud.NavReference.ManoeuvreDirection!.Value, expected);
            _out.WriteLine($"r={radius}: manoeuvre marker {off:E2} deg off the node's burn");
            Assert.True(off < 0.01, $"r={radius}: manoeuvre marker {off:F4} deg off");
        }
    }

    [Fact]
    public void The_retrograde_hold_resolves_retrograde_through_the_periapsis_crossing_the_way_the_session_does()
    {
        // The session's own inputs to the hold resolver (MaintainHoldAttitude): the HUD frame, the effective view mode and the body's spin.
        var session = Session();
        var worst = 0.0;
        for (var scale = 1.0; scale > 0.84; scale -= 0.005)
        {
            var state = TransferState(6_000_000, scale);
            session.SetPrimaryPhysics(new PhysicsState(2, state.Position, state.Velocity, session.UniversalTime, 5_000.0));
            var frame = session.BuildFlightHudSnapshot()!.Value.NavReference;
            var view = session.EffectiveViewMode;
            Assert.Equal(FlightViewMode.Orbit, view);
            var hold = StabilityHold.TryResolve(
                StabilityHoldMode.Retrograde, frame,
                NavReference.OrbitalBasisDefined(state.Position, state.Velocity),
                NavReference.ProgradeDefined(state.Position, state.Velocity, view, 21600.0),
                new Quat(0, 0, 0, 1));
            Assert.NotNull(hold);
            worst = System.Math.Max(worst, AngleDeg(Nose(hold!.Value), -state.Velocity.Normalized));
        }
        _out.WriteLine($"worst retrograde hold error {worst:E2} deg");
        Assert.True(worst < 1e-3, $"the hold was {worst:F4} deg off retrograde");
    }
}
