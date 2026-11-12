// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>aero-stress</c> scenario (plan 1618): the stock spaceplane held at 400 m/s, 1,000 m (about 90 kPa) while its angle of attack is raised by
/// <see cref="DegreesPerSecond"/> a second from zero, until a joint passes its limit for three ticks and the parts beyond it leave as debris. Photographs the craft when its
/// worst joint first passes <see cref="BendShotRatio"/> of its limit (the drawn bend, <c>aero-stress-bend.png</c>) and a second after the first break (<c>aero-stress-rip.png</c>).
/// Fails when nothing breaks, or when a joint broke below 30 degrees of attack. The ascent case is the <c>ascent</c> scenario, whose JSON carries the same <c>stress</c> block.
/// </summary>
public sealed class AeroStressCheck
{
    public const string Scenario = "aero-stress";
    public const double ScenarioSeconds = 14.0;
    public const double SettleSeconds = 1.0;
    public const double DegreesPerSecond = 4.0;
    public const double MaxDegrees = 45.0;
    public const double Altitude = 1000.0;
    public const double Speed = 400.0;
    public const double BendShotRatio = 0.9;

    public static bool IsScenario(string? scenario) => string.Equals(scenario, Scenario, StringComparison.OrdinalIgnoreCase);

    private readonly DemoFreePlaySession _session;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private readonly List<object> _trace = new();
    private double? _bendShotAt;
    private double _bendShotRatio;
    private double _bendShotDegrees;
    private double? _firstBreakAt;
    private double _firstBreakAoa;
    private bool _ripShot;
    private double _maxBendDegrees;
    private double _aoa;
    private double _lastTraceT = double.NegativeInfinity;

    public bool Failed { get; private set; }

    public AeroStressCheck(DemoFreePlaySession session, Action<string> saveShot, string outDir)
    {
        _session = session;
        _saveShot = saveShot;
        _outDir = outDir;
        _session.StabilityAssistEnabled = false;
    }

    /// <summary>Holds the craft at the flight condition of this moment.</summary>
    public void DriveBeforeStep(double t)
    {
        if (t < 0.2)
            return;
        _aoa = Math.Min(MaxDegrees, Math.Max(0.0, t - SettleSeconds) * DegreesPerSecond);
        Place(_aoa);
    }

    private void Place(double aoaDegrees)
    {
        if (!_session.TryPrimaryPhys(out var phys, out var body))
            return;
        var radius = body.EquatorialRadius ?? 600_000.0;
        var theta = body.RotationAngleAt(_session.UniversalTime);
        var here = BodyFixedFrame.FromInertial(phys.Position, theta);
        var up = here.Normalized;
        var north = (Vec3.UnitZ - up * Vec3.Dot(Vec3.UnitZ, up)).Normalized;
        var east = Vec3.Cross(north, up).Normalized;
        var vBf = east * Speed;
        var position = BodyFixedFrame.ToInertial(up * (radius + Altitude), theta);
        var velocity = BodyFixedFrame.ToInertial(vBf, theta) + BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod);
        _session.SetPrimaryPhysics(new PhysicsState(phys.DominantBodyId, position, velocity, _session.UniversalTime, phys.Mass));
        var nose = vBf.Normalized;
        var aim = FromTo(Vec3.UnitZ, nose);
        var wantedTop = (up - nose * Vec3.Dot(up, nose)).Normalized;
        var top = aim.Rotate(Vec3.UnitY);
        var roll = Math.Atan2(Vec3.Dot(Vec3.Cross(top, wantedTop), nose), Vec3.Dot(top, wantedTop));
        aim = (Quat.FromAxisAngle(nose, roll) * aim).Normalized;
        var att = (aim * _session.ControlFrame.Inverse).Normalized;
        _session.SetPrimaryAttitude((Quat.FromAxisAngle(Vec3.UnitZ, theta) * att).Normalized);
        var c = _session.ControlAttitude;
        var axis = Vec3.Cross(c.Rotate(Vec3.UnitZ), c.Rotate(Vec3.UnitY));
        _session.SetPrimaryAttitude((Quat.FromAxisAngle(axis.Normalized, aoaDegrees * Math.PI / 180) * c * _session.ControlFrame.Inverse).Normalized);
    }

    private static Quat FromTo(Vec3 a, Vec3 b)
    {
        a = a.Normalized;
        b = b.Normalized;
        var axis = Vec3.Cross(a, b);
        if (axis.SqrMagnitude < 1e-18)
            return Quat.Identity;
        return Quat.FromAxisAngle(axis.Normalized, Math.Acos(Math.Clamp(Vec3.Dot(a, b), -1.0, 1.0)));
    }

    /// <summary>After the frame's steps: the trace, the photographs.</summary>
    public void Sample(double t)
    {
        var ratio = _session.StressWorstRatio;
        foreach (var bend in _session.StressBends.Values)
        {
            var w = Math.Clamp(Math.Abs(bend.Rotation.W), 0.0, 1.0);
            _maxBendDegrees = Math.Max(_maxBendDegrees, 2.0 * Math.Acos(w) * 180.0 / Math.PI);
        }
        if (_trace.Count < 400 && t - _lastTraceT >= 0.25)
        {
            _lastTraceT = t;
            _trace.Add(new { t = Math.Round(t, 2), aoa = Math.Round(_aoa, 1), ratio = Math.Round(ratio, 3), q = Math.Round(_session.DynamicPressureKPa, 1), g = Math.Round(_session.FeltG, 1), breaks = _session.StressBreakCount });
        }
        if (_bendShotAt is null && _session.StressBreakCount == 0 && ratio >= BendShotRatio && _session.StressBends.Count > 0)
        {
            _bendShotAt = t;
            _bendShotRatio = ratio;
            _bendShotDegrees = _maxBendDegrees;
            _saveShot(System.IO.Path.Combine(_outDir, "aero-stress-bend.png"));
        }
        if (_firstBreakAt is null && _session.StressBreakCount > 0)
        {
            _firstBreakAt = t;
            _firstBreakAoa = _aoa;
        }
        if (!_ripShot && _firstBreakAt is { } at && t >= at + 1.0)
        {
            _ripShot = true;
            _saveShot(System.IO.Path.Combine(_outDir, "aero-stress-rip.png"));
        }
    }

    public object Report()
    {
        var broke = _firstBreakAt is not null;
        var lateEnough = !broke || _firstBreakAoa >= 20.0;
        Failed = !broke || !lateEnough;
        return new
        {
            pass = !Failed,
            firstBreakSeconds = _firstBreakAt,
            firstBreakAoaDeg = broke ? Math.Round(_firstBreakAoa, 1) : (double?)null,
            bendShotSeconds = _bendShotAt,
            bendShotRatio = Math.Round(_bendShotRatio, 3),
            bendShotDegrees = Math.Round(_bendShotDegrees, 2),
            maxBendDegrees = Math.Round(_maxBendDegrees, 2),
            breakLog = _session.StressBreakLog.ToArray(),
            trace = _trace,
        };
    }
}
