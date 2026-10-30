// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 368: the stock Aeris 4A's two turbofans (130 kN rated each, <c>velCurve</c>, <c>atmCurve</c>, intake air) against altitude and
/// speed, the readouts that must show the actual thrust, and the aerospike's vertical acceleration at 42 km. Install-backed: each test
/// returns when there is no install (<see cref="Plane355"/>).
/// </summary>
[Trait("Tier", "Slow")]
public class JetAltitude368Tests
{
    private readonly ITestOutputHelper _out;
    public JetAltitude368Tests(ITestOutputHelper o) => _out = o;
    private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

    private sealed record Row(double Alt, double Speed, double Thrust, double EngineRows, double Drag, double Scale, double Supply, double Demand,
        double Tank, double Twr, double Mass, double G, bool FlamedOut, double WindowThrust);

    private static Row Measure(DemoFreePlaySession s, double alt, double speed)
    {
        Plane355.Place(s, alt, speed, 1);
        for (var i = 0; i < 60 * 6; i++)
        {
            s.SetControls(new FlightControls(1, s.CurrentControls.Attitude, 0, 0, 0));
            s.Step(1.0 / 60);
        }
        var r = PlaneHandling355Tests.Read(s);
        var sn = s.CaptureFrame().Vessels[0].ForceSnapshot!.Value;
        var fans = s.EngineReadouts().Where(e => e.PartName == "turboFanEngine").ToList();
        Assert.Equal(2, fans.Count);
        var windows = s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!
            .Where(p => p.PartName == "turboFanEngine")
            .Select(p => s.GetPartInfo(DemoFreePlaySession.PrimaryVesselIndex, p.PartInstanceId)!.Value.Engine!.Value).ToList();
        Assert.True(s.TryPrimaryPhys(out var ph, out var body));
        var g = body.Mu / (ph.Position.Magnitude * ph.Position.Magnitude);
        return new Row(r.Alt, r.Speed, s.AppliedThrustNewtons, fans.Sum(e => e.ThrustNewtons), sn.DragMagnitudeNewtons, s.LastJet.Scale,
            s.LastIntakeProductionUnitsPerSecond, s.LastJetAirDemandUnitsPerSecond, s.IntakeReadouts().Sum(x => x.TankAmount),
            s.BuildFlightHudSnapshot()!.Value.ThrustToWeightRatio, ph.Mass, g, windows.All(w => w.IsFlamedOut), windows.Sum(w => w.CurrentThrustNewtons));
    }

    /// <summary>
    /// The turbofans on the Aeris climb profile, full throttle, 6 s after placing the plane. The readouts (engine rows, part window,
    /// HUD thrust-to-weight) show the actual thrust, which collapses with the air; the intake gathers in proportion to the air.
    /// </summary>
    [InstallFact]
    public void Whiplash_thrust_intake_and_readouts_follow_the_air()
    {
        var s = Plane355.Make();
        Assert.NotNull(s);
        s.StabilityAssistEnabled = true;
        s.SetControls(new FlightControls(1, s.CurrentControls.Attitude, 0, 0, 0, StageRequested: true));
        s.Step(1.0 / 60);
        var table = new List<Row>();
        var alts = new[] { 5000.0, 10000, 15000, 20000, 25000, 30000, 35000, 40000, 42000, 45000 };
        var speeds = new[] { 450.0, 700, 1000 };
        foreach (var alt in alts)
            foreach (var speed in speeds)
            {
                var row = Measure(s, alt, speed);
                table.Add(row);
                _out.WriteLine(string.Format(Ci, "alt {0:F0} v {1:F0} thrust {2:F1}kN (window {3:F1}) drag {4:F1} scale {5:F3} supply {6:F2} demand {7:F2} tank {8:F2} twr {9:F3} flamedOut {10}",
                    row.Alt, row.Speed, row.Thrust / 1000, row.WindowThrust / 1000, row.Drag / 1000, row.Scale, row.Supply, row.Demand, row.Tank, row.Twr, row.FlamedOut));
                // Every readout shows what the engines deliver, not the 260 kN the two are rated at.
                Assert.InRange(row.EngineRows, row.Thrust * 0.97 - 100, row.Thrust * 1.03 + 100);
                Assert.InRange(row.WindowThrust, row.Thrust * 0.97 - 100, row.Thrust * 1.03 + 100);
                Assert.InRange(row.Twr * row.Mass * row.G, row.Thrust * 0.9 - 100, row.Thrust * 1.1 + 100);
            }

        Row At(double alt, double v) => table[Array.IndexOf(alts, alt) * speeds.Length + Array.IndexOf(speeds, v)];

        // Thin air: 42 km gives under a kilonewton at every speed (rated 260 kN), and the part window calls it flamed out.
        foreach (var v in new[] { 450.0, 700, 1000 })
        {
            var row = At(42000, v);
            Assert.True(row.Thrust < 1000, $"thrust at 42 km, {v} m/s: {row.Thrust:F0} N");
            Assert.True(row.FlamedOut);
            Assert.False(At(5000, v).FlamedOut);
            Assert.True(At(5000, v).Thrust > 300_000);
        }

        // Intake gathering is density times (speed + intakeSpeed): 42 km over 5 km follows the density ratio (0.00077 and 0.638 kg/m3).
        var densityRatio = 0.00077 / 0.638;
        Assert.InRange(At(42000, 700).Supply / At(5000, 700).Supply, densityRatio * 0.6, densityRatio * 1.6);
        Assert.True(At(42000, 1000).Supply < 2.0, "the intakes gather about a unit a second at 42 km");

        Assert.True(At(35000, 700).Thrust < At(5000, 700).Thrust / 100);
        double Crossing(Func<Row, double> excess)
        {
            for (var i = 3; i < table.Count; i++)
                if (i % 3 == 1 && excess(table[i]) < 0 && excess(table[i - 3]) >= 0)
                {
                    var a = table[i - 3]; var b = table[i];
                    return a.Alt + (b.Alt - a.Alt) * excess(a) / (excess(a) - excess(b));
                }
            return double.NaN;
        }
        var thrustEqualsDrag = Crossing(r => r.Thrust - r.Drag);
        var thrustEqualsWeight = Crossing(r => r.Thrust - r.Mass * r.G);
        _out.WriteLine(string.Format(Ci, "at 700 m/s: thrust = drag at {0:F0} m, thrust = weight at {1:F0} m, first altitude with the part window flamed out (thrust factor under {2:P0}): {3:F0} m",
            thrustEqualsDrag, thrustEqualsWeight, JetFlameout.FlameoutFraction, table.Where((r, i) => i % 3 == 1 && r.FlamedOut).Min(r => r.Alt)));
        // Plan 369: the engines flame out at 5 % of rated (about 27 km), so thrust drops below the drag there, not at 37 km.
        Assert.InRange(thrustEqualsDrag, 25000, 40000);
        Assert.InRange(thrustEqualsWeight, 15000, 25000);
    }

    private static double GammaDeg(DemoFreePlaySession s)
    {
        Assert.True(s.TryPrimaryPhys(out var ph, out var body));
        var vAir = ph.Velocity - Sim.Frames.BodyFixedFrame.SurfaceVelocity(ph.Position, body.RotationPeriod);
        return System.Math.Asin(System.Math.Clamp(Vec3.Dot(vAir.Normalized, ph.Position.Normalized), -1, 1)) * 180 / System.Math.PI;
    }

    private const double ClimbSpeed = 700;

    /// <summary>
    /// A climb from 3 km with the throttle capping the speed at 700 m/s (so the airframe survives; plan 191) and the nose held at 10 degrees
    /// of climb while there is spare thrust. It levels off at about 15 km on 13 % throttle: the wing runs out of lift at the AoA limit,
    /// not the engines (the thrust table above puts the thrust limit near 37 km).
    /// </summary>
    [InstallFact]
    public void Climb_at_capped_speed_levels_off_where_lift_runs_out()
    {
        var s = Plane355.Make();
        Assert.NotNull(s);
        s.StabilityAssistEnabled = true;
        s.SetControls(new FlightControls(1, s.CurrentControls.Attitude, 0, 0, 0, StageRequested: true));
        s.Step(1.0 / 60);
        Plane355.Place(s, 3000, 300, 2);
        double maxAlt = 0, lastThrottle = 1;
        for (var step = 0; step < 60 * 240; step++)
        {
            var r = PlaneHandling355Tests.Read(s);
            var g = GammaDeg(s);
            var pitch = PlaneHandling355Tests.PitchAngle(s);
            var throttle = System.Math.Clamp((ClimbSpeed + 20 - r.Speed) * 0.1, 0.0, 1.0);
            var target = throttle < 0.99 ? 10.0 : System.Math.Clamp(0.05 * (r.Speed - ClimbSpeed), -3.0, 10.0);
            var aoaCmd = System.Math.Clamp(0.5 * (target - g), -3.0, 6.0) + 1.5;
            var rate = System.Math.Clamp((g + aoaCmd - pitch) * 0.1, -0.3, 0.3);
            s.SetControls(new FlightControls(throttle, s.CurrentControls.Attitude, -rate, 0, 0));
            s.Step(1.0 / 60);
            maxAlt = System.Math.Max(maxAlt, r.Alt);
            lastThrottle = throttle;
            if (step % 1200 == 0)
                _out.WriteLine(string.Format(Ci, "t {0:F0} alt {1:F0} v {2:F0} gamma {3:F1} aoa {4:F1} vs {5:F1} thrust {6:F1}kN thr {7:F2} scale {8:F3} supply {9:F1} demand {10:F2}",
                    step / 60.0, r.Alt, r.Speed, g, r.Aoa, r.Vs, s.AppliedThrustNewtons / 1000, throttle, s.LastJet.Scale,
                    s.LastIntakeProductionUnitsPerSecond, s.LastJetAirDemandUnitsPerSecond));
        }
        _out.WriteLine(string.Format(Ci, "max altitude {0:F0} m, final throttle {1:F2}", maxAlt, lastThrottle));
        Assert.InRange(maxAlt, 12000, 20000);
        Assert.True(lastThrottle < 0.5, "the engines still have spare thrust where the wing gives out");
    }

    /// <summary>
    /// The owner's aerospike check: the vertical acceleration the sim integrates equals the one the forces predict (thrust, drag and lift
    /// along the local up, minus gravity, plus the centrifugal term of the tangential speed) at 42 km, pitched level and 10 degrees up.
    /// </summary>
    [InstallTheory]
    [InlineData(10.0)]
    [InlineData(0.0)]
    public void Rocket_at_42_km_vertical_acceleration_follows_the_forces(double aoa)
    {
        var s = Plane355.Make();
        Assert.NotNull(s);
        s.StabilityAssistEnabled = true;
        for (var k = 0; k < 3 && !s.EngineReadouts().Any(e => e.PartName == "toroidalAerospike" && e.Activated); k++)
        {
            s.SetControls(new FlightControls(1, s.CurrentControls.Attitude, 0, 0, 0, StageRequested: true));
            s.Step(1.0 / 60);
        }
        Assert.Contains(s.EngineReadouts(), e => e.PartName == "toroidalAerospike" && e.Activated);
        Plane355.Place(s, 42000, 1000, aoa);
        Assert.True(s.TryPrimaryPhys(out _, out var body));
        double maxErr = 0, maxA = 0;
        for (var i = 0; i < 60 * 10; i++)
        {
            Assert.True(s.TryPrimaryPhys(out var a, out _));
            s.SetControls(new FlightControls(1, s.CurrentControls.Attitude, 0, 0, 0));
            s.Step(1.0 / 60);
            Assert.True(s.TryPrimaryPhys(out var b, out _));
            var sn = s.CaptureFrame().Vessels[0].ForceSnapshot!.Value;
            var up = (a.Position + b.Position).Normalized;
            var r = (a.Position.Magnitude + b.Position.Magnitude) / 2;
            var vMid = (a.Velocity + b.Velocity) * 0.5;
            var vTan = (vMid - up * Vec3.Dot(vMid, up)).Magnitude;
            var measured = (Vec3.Dot(b.Velocity, b.Position.Normalized) - Vec3.Dot(a.Velocity, a.Position.Normalized)) * 60;
            var f = sn.ThrustAcceleration + sn.DragForce + sn.LiftForce;   // the snapshot field is named acceleration but holds newtons
            var predicted = Vec3.Dot(f, up) / b.Mass - body.Mu / (r * r) + vTan * vTan / r;
            if (i > 30)
            {
                maxErr = System.Math.Max(maxErr, System.Math.Abs(measured - predicted));
                maxA = System.Math.Max(maxA, System.Math.Abs(measured));
            }
            if (i % 120 == 60)
            {
                var nose = s.ControlAttitude.Rotate(Vec3.UnitZ);
                var rd = PlaneHandling355Tests.Read(s);
                _out.WriteLine(string.Format(Ci, "aoa {0} t {1:F1} alt {2:F0} speed {3:F0} vs {4:F1} pitch {5:F1} thrust {6:F1}kN (angle to nose {7:F2} deg) mass {8:F0} g {9:F3} centrifugal {10:F3} up-accel measured {11:F3} predicted {12:F3} m/s2",
                    aoa, i / 60.0, rd.Alt, rd.Speed, rd.Vs, PlaneHandling355Tests.PitchAngle(s), sn.ThrustMagnitudeNewtons / 1000,
                    System.Math.Acos(System.Math.Clamp(Vec3.Dot(sn.ThrustAcceleration.Normalized, nose), -1, 1)) * 180 / System.Math.PI,
                    b.Mass, body.Mu / (r * r), vTan * vTan / r, measured, predicted));
            }
        }
        _out.WriteLine(string.Format(Ci, "aoa {0}: largest |measured - predicted| vertical acceleration {1:F4} m/s2 (largest |measured| {2:F3})", aoa, maxErr, maxA));
        Assert.True(maxErr < 0.01, $"vertical acceleration differs from the forces' by {maxErr:F4} m/s2");
        Assert.True(maxA > 3, "the plane really is falling at 42 km");
    }
}
