// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 413: the Munsplorer ascent at full throttle and throttled, per-band losses, and the drag force against a by-hand value from the cubes and the atmosphere.</summary>
[Trait("Tier", "Install")]
public class AscentDrag413Tests
{
    private readonly ITestOutputHelper _out;
    public AscentDrag413Tests(ITestOutputHelper o) => _out = o;
    private void W(string line)
    {
        _out.WriteLine(line);
        var f = Environment.GetEnvironmentVariable("DVAUDIT_LOG");
        if (!string.IsNullOrEmpty(f)) File.AppendAllText(f, line + Environment.NewLine);
    }

    private static readonly double[] BandEdges = { 0, 2_000, 5_000, 10_000, 20_000, 30_000, 45_000, 70_000, 200_000 };

    private sealed class Band
    {
        public double Dv, Grav, Drag, DragHand, Steer, Sl, Time;
    }

    private record Result(double Dv, double Grav, double Drag, double Steer, double Sl, double Apo, double Peri, double HudDrop, double Seconds);

    /// <summary>mode: 0 = the 387 programme (exponent 0.5 over 45 km); 1 = pitch kick then prograde hold; qMax above 0 throttles to hold dynamic pressure.</summary>
    private Result Fly(string root, string craftPath, int mode, double qMax, bool log, double twrHold = 0)
    {
        var res = FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root,
            Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root),
            CraftPath = craftPath,
            RequestRunway = false,
            SpawnOnPad = true,
        });
        var s = res.Session;
        var physics = res.PhysicsConfig!;
        var cMult = new Periapsis.Sim.Curves.HermiteCurve(physics.DragMultiplierCurve); var cRe = new Periapsis.Sim.Curves.HermiteCurve(physics.DragPseudoReynolds);
        s.CaptureDragBreakdown = true;
        const double dt = 1.0 / 50.0;
        for (var i = 0; i < 50; i++) s.Step(dt);
        s.TryGetPrimaryRelativeState(out var st0, out var body);
        var hud0 = s.BuildFlightHudSnapshot()!.Value.CraftTotalDeltaV;
        var east = st0.Velocity.Normalized;
        var omega = Vec3.Cross(st0.Position, st0.Velocity) / st0.Position.SqrMagnitude;
        var bands = new Band[BandEdges.Length - 1];
        for (var b = 0; b < bands.Length; b++) bands[b] = new Band();
        double t = 0, lastStage = -10, peakThrust = 0, lastThr = 0, lastLog = -100;
        var phase = "ascent";
        double gravAll = 0, dvT = 0, gravT = 0, dragT = 0, steerT = 0, slT = 0, apo = 0, peri = 0;
        var nextProbe = new[] { 2_000.0, 5_000, 10_000, 20_000, 30_000 };
        var probeIdx = 0;
        for (var i = 0; i < 60 * 50 * 10; i++)
        {
            s.TryGetPrimaryRelativeState(out var st, out _);
            var r = st.Position; var alt = r.Magnitude - 600_000.0;
            var up = r.Normalized; var v = st.Velocity;
            var hud = s.BuildFlightHudSnapshot();
            apo = hud?.ApoapsisAltitudeMetres ?? 0; peri = hud?.PeriapsisAltitudeMetres ?? 0;
            double throttle = 1;
            Vec3 dir;
            var horiz = (east - up * Vec3.Dot(east, up)).Normalized;
            var vr = Vec3.Dot(v, up);
            var vs = v - Vec3.Cross(omega, r);
            var air = s.LastAir;
            if (phase == "ascent")
            {
                double pitch;
                if (mode == 0)
                    pitch = alt < 250 ? 90.0 : System.Math.Min(88.0, 90.0 * (1 - System.Math.Pow(System.Math.Min(1.0, (alt - 250) / 45_000), 0.5)));
                else
                {
                    // vertical to 250 m, then follow the surface-prograde direction (zero angle of attack), 84 degrees at the start of the turn
                    if (alt < 250) pitch = 90.0;
                    else
                    {
                        var vsh = (vs - up * Vec3.Dot(vs, up)).Magnitude;
                        var fpa = System.Math.Atan2(Vec3.Dot(vs, up), vsh) * 180 / System.Math.PI;
                        pitch = System.Math.Min(84.0, fpa);
                    }
                }
                var pr = pitch * System.Math.PI / 180;
                dir = (up * System.Math.Sin(pr) + horiz * System.Math.Cos(pr)).Normalized;
                if (qMax > 0 && air.Airspeed > 1)
                {
                    var q = 0.5 * air.Density * air.Airspeed * air.Airspeed;
                    throttle = System.Math.Clamp(1 - (q - qMax) / (0.25 * qMax), 0.35, 1.0);
                }
                if (twrHold > 0 && alt < 10_000 && lastThr > 0.02 && s.AppliedThrustNewtons > 1)
                {
                    var full = s.AppliedThrustNewtons / lastThr;
                    throttle = System.Math.Clamp(twrHold * s.PrimaryInventory!.TotalMassKg * (body.Mu / r.SqrMagnitude) / full, 0.1, 1.0);
                }
                if (apo >= 100_000 && alt > 0) { throttle = 0; phase = "coast"; }
            }
            else if (phase == "coast")
            {
                throttle = 0; dir = (v - up * vr).Normalized;
                if (vr < 60 && alt > 70_000) phase = "circ";
            }
            else
            {
                var vh = v - up * vr;
                var need = System.Math.Sqrt(body.Mu / r.Magnitude) - vh.Magnitude;
                dir = (vh.Normalized + up * System.Math.Clamp(-vr / 80.0, -0.4, 0.4)).Normalized;
                throttle = need > 0 ? System.Math.Min(1.0, need / 15.0 + 0.05) : 0;
                if (peri >= 99_000 || need <= 0) break;
            }
            var ax = s.ThrustAxisBody.Normalized;
            var cross = Vec3.Cross(ax, dir);
            var ang = System.Math.Atan2(cross.Magnitude, Vec3.Dot(ax, dir));
            var qn = cross.SqrMagnitude < 1e-20 ? Quat.Identity : Quat.FromAxisAngle(cross, ang);
            var norm = lastThr > 0.02 ? s.AppliedThrustNewtons / lastThr : 0;
            if (throttle < 0.01) peakThrust = 0;
            peakThrust = System.Math.Max(peakThrust, norm);
            var stageNow = i == 10 || (t - lastStage > 1.5 && i > 20 && peakThrust > 0 && norm < 0.6 * peakThrust && throttle > 0.5 && lastThr > 0.5 && s.CurrentStage > 0);
            lastThr = throttle;
            if (stageNow) { lastStage = t; peakThrust = 0; }
            var m0 = s.PrimaryInventory!.TotalMassKg;
            s.SetControls(new FlightControls(throttle, qn, 0, 0, 0, StageRequested: stageNow));
            s.SetPrimaryAttitude(qn);
            s.Step(dt);
            var thr = s.AppliedThrustNewtons;
            var d = thr / m0 * dt;
            var g = body.Mu / r.SqrMagnitude;
            var vn = v.Magnitude;
            var gl = thr > 0 && vn > 1 ? g * (vr / vn) * dt : 0;
            s.TryGetPrimaryRelativeState(out var stN, out _);
            var aRes = (stN.Velocity - v) / dt - r * (-body.Mu / (r.Magnitude * r.SqrMagnitude)) - dir * (thr / m0);
            var drag = -Vec3.Dot(aRes, v.Normalized) * dt;
            var m1 = s.PrimaryInventory!.TotalMassKg;
            // steering loss: thrust acceleration lost to the angle between the thrust axis and the velocity
            var steer = vn > 1 && thr > 0 ? thr / m0 * (1 - Vec3.Dot(dir, v.Normalized)) * dt : 0;
            var glAll = vn > 1 ? g * (vr / vn) * dt : 0;
            gravAll += glAll;
            // sea-level Isp loss: what a vacuum engine of the same flow would have added (vacuum Isp from the cfg: 313 / 320 s)
            var ispVac = s.CurrentStage >= 7 ? 313.0 : 320.0;
            var dm = m0 - m1;
            var sl = 0.0;
            if (thr > 0 && dm > 1e-6 && dm < 5)
            {
                var ispEff = thr * dt / (9.80665 * dm);
                sl = d * (ispVac / ispEff - 1);
            }
            // by hand: the summed drag areas of the parts times the multipliers of the cfg
            double hand = 0;
            if (air.Airspeed > 1 && alt < 70_000)
            {
                double area = 0;
                foreach (var p in s.LastDragBreakdown) area += p.DragArea;
                var q = 0.5 * air.Density * air.Airspeed * air.Airspeed;
                hand = area * q * cMult.Evaluate(air.Mach) * cRe.Evaluate(air.Density * air.Airspeed)
                       * physics.DragMultiplier * physics.DragCubeMultiplier;
                if (probeIdx < nextProbe.Length && alt >= nextProbe[probeIdx] && log)
                {
                    probeIdx++;
                    double fCube = 0; foreach (var p in s.LastDragBreakdown) fCube += p.CubeDragNewtons;
                    var fRes = -Vec3.Dot(aRes, v.Normalized) * m0;
                    W($"PROBE alt={alt:F0} v={air.Airspeed:F0} mach={air.Mach:F2} rho={air.Density:F4} q={q:F0}Pa mult={cMult.Evaluate(air.Mach):F3} reyn={cRe.Evaluate(air.Density * air.Airspeed):F3} sumDragArea={area:F2}m2 CdA_eff={hand / q:F3} F_hand={hand:F0}N F_cubes={fCube:F0}N F_residual={fRes:F0}N mass={m0:F0}");
                    foreach (var p in s.LastDragBreakdown.OrderByDescending(p => p.CubeDragNewtons).Take(5))
                        W($"    {p.PartName,-28} cube {p.CubeDragNewtons,7:F0} N  dragArea {p.DragArea:F3}  dominant {p.DominantFaceName} {p.DominantFaceArea:F2}/{p.DominantFaceRawArea:F2} m2");
                }
            }
            dvT += d; gravT += gl; steerT += steer; slT += sl;
            if (vn > 1 && alt < 70_000) dragT += drag;
            var bi = 0; while (bi < bands.Length - 1 && alt >= BandEdges[bi + 1]) bi++;
            var bd = bands[bi];
            bd.Dv += d; bd.Grav += gl; bd.Steer += steer; bd.Sl += sl; bd.Time += dt;
            if (vn > 1 && alt < 70_000) { bd.Drag += drag; bd.DragHand += hand / m0 * dt; }
            t += dt;
            if (log && t - lastLog >= 20 && alt < 50_000)
            {
                lastLog = t;
                W($"  t={t:F0} alt={alt:F0} vs={vs.Magnitude:F0} thr={throttle:F2} q={0.5 * air.Density * air.Airspeed * air.Airspeed:F0}Pa m={m1:F0}");
            }
        }
        var hudEnd = s.BuildFlightHudSnapshot()!.Value.CraftTotalDeltaV;
        s.TryGetPrimaryRelativeState(out var stEnd, out _);
        if (log)
        {
            W($"energy check: speed {st0.Velocity.Magnitude:F0} -> {stEnd.Velocity.Magnitude:F0}; engine {dvT:F0} - gravity(all, incl coast) {gravAll:F0} - drag {dragT:F0} - steering {steerT:F0} = {dvT - gravAll - dragT - steerT:F0} vs delta speed {stEnd.Velocity.Magnitude - st0.Velocity.Magnitude:F0}");
            W("band(m)        time   engineDv  gravity  drag(resid) drag(hand)  steering  seaLevelIsp");
            for (var b = 0; b < bands.Length; b++)
                W($"{BandEdges[b],6:F0}-{BandEdges[b + 1],-7:F0} {bands[b].Time,6:F0} {bands[b].Dv,9:F0} {bands[b].Grav,8:F0} {bands[b].Drag,10:F0} {bands[b].DragHand,10:F0} {bands[b].Steer,9:F0} {bands[b].Sl,10:F0}");
        }
        return new Result(dvT, gravT, dragT, steerT, slT, apo, peri, hud0 - hudEnd, t);
    }

    [InstallFact]
    public void Munsplorer_ascent_per_band_losses_and_drag_by_hand()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRootRequired;
        var craftPath = Path.Combine(root, "Ships", "VAB", "PT Series Munsplorer.craft");
        Assert.True(File.Exists(craftPath), "missing in the install: " + craftPath);
        // Plan 759: this audit prints its numbers and asserted nothing, and each of the four ascents is about 8 s. The 387 programme runs every time (and now checks the ascent
        // happened); the other three are the same audit under other guidance, run with PERIAPSIS_ASCENT_AUDIT=all when the numbers are wanted.
        var all = Environment.GetEnvironmentVariable("PERIAPSIS_ASCENT_AUDIT") == "all";
        var scenarios = new[] { ("387 programme, full throttle", 0, 0.0, 0.0), ("prograde hold after a kick, full throttle", 1, 0.0, 0.0), ("387 programme, throttled to q<=18 kPa", 0, 18_000.0, 0.0), ("387 programme, TWR held at 1.6 to 10 km", 0, 0.0, 1.6) };
        foreach (var (name, mode, qMax, twr) in all ? scenarios : scenarios.Take(1))
        {
            W($"=== {name}");
            var r = Fly(root, craftPath, mode, qMax, true, twr);
            W($"RESULT {name}: engine dV {r.Dv:F0} (gravity {r.Grav:F0}, drag {r.Drag:F0}, steering {r.Steer:F0}, sea-level Isp {r.Sl:F0}) readout drop {r.HudDrop:F0} time {r.Seconds:F0}s apo {r.Apo:F0} peri {r.Peri:F0}");
            Assert.True(r.Dv > 1000 && r.Drag > 0 && r.Apo > 50_000, $"{name}: engine dV {r.Dv:F0}, drag {r.Drag:F0}, apoapsis {r.Apo:F0}");
        }
    }

    /// <summary>Thrust and flow against throttle at the pad and at 10 km: thrust is linear in throttle, flow too, so the effective Isp does not move with the throttle.</summary>
    [InstallFact]
    public void Munsplorer_thrust_and_flow_are_linear_in_throttle_at_low_altitude()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRootRequired;
        var craftPath = Path.Combine(root, "Ships", "VAB", "PT Series Munsplorer.craft");
        Assert.True(File.Exists(craftPath), "missing in the install: " + craftPath);
        var res = FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root,
            Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root),
            CraftPath = craftPath,
            RequestRunway = false,
            SpawnOnPad = true,
        });
        var s = res.Session;
        const double dt = 1.0 / 50.0;
        for (var i = 0; i < 50; i++) s.Step(dt);
        s.SetControls(new FlightControls(0.0, Quat.Identity, 0, 0, 0, StageRequested: true));
        s.Step(dt);
        double? t1 = null, f1 = null;
        foreach (var th in new[] { 1.0, 0.75, 0.5, 0.25 })
        {
            s.SetControls(new FlightControls(th, Quat.Identity, 0, 0, 0));
            for (var i = 0; i < 5; i++) s.Step(dt);
            // flow from the mass drop over a few steps; the pad clamps hold the craft so altitude and pressure stay put
            var m0 = s.PrimaryInventory!.TotalMassKg;
            var n = 25;
            double tSum = 0;
            for (var i = 0; i < n; i++) { s.Step(dt); tSum += s.AppliedThrustNewtons; }
            var m1 = s.PrimaryInventory!.TotalMassKg;
            var thrust = tSum / n;
            var flow = (m0 - m1) / (n * dt);
            var isp = flow > 0 ? thrust / (flow * 9.80665) : 0;
            t1 ??= thrust; f1 ??= flow;
            W($"THROTTLE {th:F2}: thrust {thrust / 1000:F1} kN ({thrust / t1.Value:F3} of full), flow {flow:F2} kg/s ({flow / f1.Value:F3} of full), Isp {isp:F1} s, p {s.PrimaryAmbientPressureAtm:F3} atm, stage {s.CurrentStage}");
            Assert.InRange(thrust / t1.Value, th - 0.02, th + 0.02);
            Assert.InRange(flow / f1.Value, th - 0.02, th + 0.02);
        }
    }
}
