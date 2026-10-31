// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>What <c>-harness crash</c> flies: the case name (<c>-scenario</c>), the speed and descent angle, and whether the gear is brought up first.</summary>
public readonly record struct CrashOptions(string Case, double SpeedMetresPerSecond, double DescentDegrees, bool GearUp, double HeightMetres)
{
    /// <summary>The options for a case: <c>plane</c> (the owner's acceptance case: the stock plane at 150 m/s into flat ground), <c>nose</c> (nose-in at 60 m/s), <c>big</c> (a 600-part craft dropped upright).</summary>
    public static CrashOptions For(string? name, double speed, double descent, bool gearUp)
    {
        // NaN: not given on the command line, the case's own value.
        var c = (name ?? "plane").ToLowerInvariant();
        return c switch
        {
            "nose" => new CrashOptions(c, double.IsNaN(speed) ? 60.0 : speed, double.IsNaN(descent) ? 60.0 : descent, gearUp, 30.0),
            "big" => new CrashOptions(c, double.IsNaN(speed) ? 40.0 : speed, double.IsNaN(descent) ? 90.0 : descent, gearUp, 60.0),
            _ => new CrashOptions("plane", double.IsNaN(speed) ? 150.0 : speed, double.IsNaN(descent) ? 8.0 : descent, gearUp, 30.0),
        };
    }
}

/// <summary>
/// The <c>crash</c> scenario (plan 729 phase 1): the controlled craft is put in the air a short way over flat ground with a speed and a flight-path angle, and flown into the
/// ground. It measures what the crash does: the parts the cascade destroyed are gone from every vessel, the craft breaks into several pieces that move (not held where they are),
/// nothing is pinned whole, and the pieces are removed again after a while. Cases: <c>plane</c> (run with <c>-site runway</c>, the Aeris 4A: the owner's case), <c>nose</c> and <c>big</c>
/// (<c>-craft</c> a 600-part craft from <c>tools/gen-big-craft.py</c>, dropped upright; the numbers the performance budget names). The session is the player's own; only the first
/// placement is a test seam (<see cref="DemoFreePlaySession.SetPrimaryPhysics"/>). Pictures: before, just after the break, at rest and at the end.
/// </summary>
public sealed class CrashCheck
{
    public const string Scenario = "crash";
    public const double ScenarioSeconds = 86.0;

    public static bool IsScenario(string? scenario) => string.Equals(scenario, Scenario, StringComparison.OrdinalIgnoreCase);

    private const int P = DemoFreePlaySession.PrimaryVesselIndex;

    private readonly DemoFreePlaySession _session;
    private readonly CrashOptions _options;
    private readonly Action<string> _shot;
    private readonly string _outDir;
    private readonly Action _finish;
    private bool _gearToggled, _placed, _impact;
    private double _placeAt = 1.0, _impactAt = -1;
    private double _closing;
    private int _partsBefore, _destroyedCount, _vesselsPeak, _awakePeak;
    private HashSet<string> _idsBefore = new();
    private HashSet<string> _destroyedIds = new();
    private bool _shotBefore, _shotAfter, _shotRest;
    private double _speedFrameAfter = -1, _maxPieceSpeed;
    private int _stepsAfterImpact;
    private int _destroyedStillThere = -1;
    private int _vesselsAtImpact, _vesselsAt1s = -1;
    private readonly List<object> _timeline = new();
    private double _nextSecond;
    private double _lastT;
    private bool _crashedWhole;
    private bool _endShot;

    /// <summary>True when a measurement failed (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    public CrashCheck(DemoFreePlaySession session, CrashOptions options, Action<string> shot, string outDir, Action finish)
    {
        _session = session;
        _options = options;
        _shot = shot;
        _outDir = outDir;
        _finish = finish;
        _placeAt = options.GearUp ? 9.5 : 1.0;
    }

    /// <summary>Puts the craft in the air at the start, then lets the session fly it.</summary>
    public void DriveBeforeStep(double t)
    {
        _lastT = t;
        if (_options.GearUp && !_gearToggled && t >= 0.5)
        {
            _gearToggled = true;
            _session.ExecuteAction(P, null!, DemoFreePlaySession.ActionToggleGear);
        }
        if (!_placed && t >= _placeAt)
        {
            _placed = true;
            Place();
            _partsBefore = _session.World.Vessels[P].AssemblyParts?.Count ?? 0;
            _idsBefore = IdsOf(P);
        }
        if (_placed && !_shotBefore && !_impact && t >= _placeAt + 0.12)
        {
            _shotBefore = true;
            _shot(Path.Combine(_outDir, $"crash-{_options.Case}-before.png"));
        }
    }

    /// <summary>The state after each step.</summary>
    public void Sample(double t)
    {
        if (!_placed)
            return;
        var vessels = _session.World.Vessels;
        if (!_impact && _session.BreakupCount > 0)
        {
            _impact = true;
            _impactAt = t;
            _closing = _session.LastImpact?.Speed ?? 0.0;
            _destroyedIds = new HashSet<string>(StringComparer.Ordinal);
            if (_session.LastImpact is { } last)
                foreach (var d in last.Destroyed)
                    _destroyedIds.Add(d.PartInstanceId);
            _destroyedCount = _destroyedIds.Count;
            _vesselsAtImpact = vessels.Count;
            _crashedWhole = _session.IsCrashed && (vessels[P].AssemblyParts?.Count ?? 0) > 0;
            _nextSecond = t;
        }
        if (_impact)
        {
            _stepsAfterImpact++;
            _vesselsPeak = Math.Max(_vesselsPeak, vessels.Count);
            var awake = 0;
            var speedNow = 0.0;
            for (var i = P + 1; i < vessels.Count; i++)
            {
                if (vessels[i].LandedBodyFixed is not null)
                    continue;
                awake++;
                speedNow = Math.Max(speedNow, SpeedOver(i));
            }
            _awakePeak = Math.Max(_awakePeak, awake);
            _maxPieceSpeed = Math.Max(_maxPieceSpeed, speedNow);
            if (_stepsAfterImpact == 2)
                _speedFrameAfter = speedNow;
            if (t >= _impactAt + 1.0 && _vesselsAt1s < 0)
                _vesselsAt1s = vessels.Count;
            if (_destroyedStillThere < 0 && _stepsAfterImpact == 3)
                _destroyedStillThere = CountDestroyedStillPresent();
            if (!_shotAfter && t >= _impactAt + 0.5)
            {
                _shotAfter = true;
                _shot(Path.Combine(_outDir, $"crash-{_options.Case}-after.png"));
            }
            if (!_shotRest && t >= _impactAt + 5.0)
            {
                _shotRest = true;
                _shot(Path.Combine(_outDir, $"crash-{_options.Case}-rest.png"));
            }
            if (t >= _nextSecond)
            {
                var landed = 0;
                for (var i = P + 1; i < vessels.Count; i++)
                    if (vessels[i].LandedBodyFixed is not null)
                        landed++;
                _timeline.Add(new { sinceImpact = Math.Round(t - _impactAt, 1), vessels = vessels.Count, awake, atRest = landed, tracked = _session.CrashPieceCount, despawned = _session.CrashPiecesDespawnedCount });
                _nextSecond += _options.Case == "big" ? 1.0 : 5.0;
            }
            var tail = _options.Case == "big" ? 14.0 : 66.0;
            if (t >= _impactAt + tail - 0.05 && !_endShot)
            {
                _endShot = true;
                _shot(Path.Combine(_outDir, $"crash-{_options.Case}-end.png"));
                _finish();
            }
        }
        else if (t > _placeAt + 12.0)
        {
            // Nothing happened for twelve seconds after the placement: the report says so and the scenario ends.
            _finish();
        }
    }

    private int CountDestroyedStillPresent()
    {
        var found = 0;
        var vessels = _session.World.Vessels;
        for (var i = 0; i < vessels.Count; i++)
            if (vessels[i].AssemblyParts is { } parts)
                foreach (var part in parts)
                    if (_destroyedIds.Contains(part.PartInstanceId))
                        found++;
        return found;
    }

    private HashSet<string> IdsOf(int index)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (_session.World.Vessels[index].AssemblyParts is { } parts)
            foreach (var part in parts)
                ids.Add(part.PartInstanceId);
        return ids;
    }

    private double SpeedOver(int index)
    {
        var entry = _session.World.Vessels[index];
        BodyRecord? found = null;
        foreach (var candidate in _session.World.Bodies)
            if (candidate.Id == entry.Vessel.DominantBodyId)
                found = candidate;
        if (found is not { } body)
            return 0.0;
        var state = entry.Vessel.RelativeState(body.Mu);
        return (state.Velocity - BodyFixedFrame.SurfaceVelocity(state.Position, body.RotationPeriod)).Magnitude;
    }

    private void Place()
    {
        if (!_session.TryPrimaryPhys(out var phys, out var body))
            return;
        var theta = body.RotationAngleAt(_session.UniversalTime);
        var here = BodyFixedFrame.FromInertial(phys.Position, theta);
        var up = here.Normalized;
        var north = (Vec3.UnitZ - up * Vec3.Dot(Vec3.UnitZ, up)).Normalized;
        var east = Vec3.Cross(north, up).Normalized;
        var d = _options.DescentDegrees * Math.PI / 180.0;
        var vBodyFixed = east * (_options.SpeedMetresPerSecond * Math.Cos(d)) - up * (_options.SpeedMetresPerSecond * Math.Sin(d));
        var position = BodyFixedFrame.ToInertial(up * (here.Magnitude + _options.HeightMetres), theta);
        var velocity = BodyFixedFrame.ToInertial(vBodyFixed, theta) + BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod);
        var attitudeBefore = _session.EffectiveAttitude;
        _session.SetPrimaryPhysics(new Periapsis.Sim.Physics.PhysicsState(phys.DominantBodyId, position, velocity, _session.UniversalTime, phys.Mass));
        if (_options.Case == "big")
        {
            _session.SetPrimaryAttitude(attitudeBefore); // upright as it stood on the pad
            return;
        }
        // Nose along the flight path, wings level (the placement of the handling tests, no angle of attack).
        var nose = vBodyFixed.Normalized;
        var aim = FromTo(Vec3.UnitZ, nose);
        var wantedTop = (up - nose * Vec3.Dot(up, nose)).Normalized;
        var top = aim.Rotate(Vec3.UnitY);
        var roll = Math.Atan2(Vec3.Dot(Vec3.Cross(top, wantedTop), nose), Vec3.Dot(top, wantedTop));
        aim = (Quat.FromAxisAngle(nose, roll) * aim).Normalized;
        var attitude = (aim * _session.ControlFrame.Inverse).Normalized;
        _session.SetPrimaryAttitude((Quat.FromAxisAngle(Vec3.UnitZ, theta) * attitude).Normalized);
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

    /// <summary>The scenario's JSON object.</summary>
    public object Report()
    {
        var vessels = _session.World.Vessels;
        var primaryParts = vessels.Count > P ? vessels[P].AssemblyParts?.Count ?? 0 : 0;
        var checks = new List<(string Name, bool Pass)>
        {
            ("the craft hit the ground and the breakup ran", _impact),
            ("at least one part was destroyed", _destroyedCount >= 1),
            ("the destroyed parts are gone from every vessel", _impact && _destroyedStillThere == 0),
            ("nothing was left whole: the craft lost parts or all of them", _impact && (primaryParts < _partsBefore || _session.IsCrashed)),
        };
        if (_options.Case != "big")
        {
            var total = _session.IsCrashed && primaryParts == 0;
            // A total loss (every part past its tolerance) leaves nothing to break into; a partial one leaves pieces that fly.
            checks.Add(("it came apart into several pieces, or was lost whole with nothing left", _impact && (total || _vesselsPeak >= 4)));
            checks.Add(("the pieces move after the break (not held where they were)", _impact && (total || _speedFrameAfter > 1.0 || _maxPieceSpeed > 1.0)));
            checks.Add(("the controlled vessel is not a whole wreck pinned in place", _impact && !_crashedWhole));
            checks.Add(("the pieces were removed again by the end", _impact && vessels.Count <= 1 + ControllablePieces()));
            checks.Add(("no crash piece is still tracked at the end", _impact && _session.CrashPieceCount == 0));
        }
        else
        {
            checks.Add(("a 600-part craft broke up within the 50 ms budget [H]", _impact && _session.LastBreakupMilliseconds <= 50.0));
        }
        var rows = new List<object>();
        foreach (var (name, pass) in checks)
        {
            Failed |= !pass;
            rows.Add(new { check = name, pass });
        }
        return new
        {
            checks = rows,
            options = new { _options.Case, speed = _options.SpeedMetresPerSecond, descentDeg = _options.DescentDegrees, gearUp = _options.GearUp },
            impactAtSeconds = _impactAt,
            closingSpeedMetresPerSecond = Math.Round(_closing, 1),
            partsBefore = _partsBefore,
            destroyedParts = _destroyedCount,
            destroyedPartsStillPresentThreeStepsLater = _destroyedStillThere,
            primaryPartsAtEnd = primaryParts,
            vesselsAtImpact = _vesselsAtImpact,
            vesselsOneSecondAfter = _vesselsAt1s,
            vesselsPeak = _vesselsPeak,
            vesselsAtEnd = vessels.Count,
            awakePiecesPeak = _awakePeak,
            pieceSpeedTwoStepsAfterMetresPerSecond = Math.Round(_speedFrameAfter, 2),
            fastestPieceMetresPerSecond = Math.Round(_maxPieceSpeed, 2),
            crashed = _session.IsCrashed,
            breakupMilliseconds = Math.Round(_session.LastBreakupMilliseconds, 3),
            piecesDespawned = _session.CrashPiecesDespawnedCount,
            timeline = _timeline,
        };
    }

    private int ControllablePieces()
    {
        var n = 0;
        for (var i = P + 1; i < _session.World.Vessels.Count; i++)
            if (!_session.IsUncontrollableVessel(i))
                n++;
        return n;
    }
}
