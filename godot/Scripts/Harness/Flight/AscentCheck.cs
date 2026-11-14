// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Time;

namespace Periapsis.GodotHead;

/// <summary>
/// The harness scenario <c>ascent</c> (plan 268, roadmap step 4's "done when"): Kerbal X from the pad to an orbit whose periapsis is above the
/// atmosphere, flown the way a player flies it, and nothing else. The script has no access to the sim: it reads only what the HUD shows
/// (<see cref="FlightHudSnapshot"/>: altitude, vertical and surface speed, heading, pitch, apoapsis, periapsis, the vessel axes the navball is drawn
/// from, the stage stack's fuel bars) and its output is one <see cref="FlightKeyState"/> per frame (the keys W/S/A/D, Z, X, T, Space, the warp
/// keys) handed to <see cref="FlightInput.Apply(in FlightKeyState, double)"/>, the code the keyboard goes through, plus presses of the HUD's
/// stability-assist hold buttons. It is a test of the controls and the HUD wiring, not an autopilot.
/// </summary>
/// <remarks>
/// <para>Phases: stability assist on, full throttle, stage; climb straight up to <see cref="KickAltitudeMetres"/>; tilt the nose east to
/// <see cref="KickPitchDegrees"/> with the pitch and yaw keys (closed on the nose direction against the vessel axes, with the predicted error, so the
/// pulses end before the nose arrives); hold that attitude until the velocity has come round to the nose, then the Prograde hold button; stage when the
/// fuel bar of the burning stage is empty; cut the throttle at <see cref="TargetApoapsisMetres"/>; coast under warp (the warp keys, a step at a time)
/// to just before the apoapsis; burn prograde until the periapsis clears <see cref="TargetPeriapsisMetres"/>; cut.</para>
/// </remarks>
public sealed class AscentCheck
{
    public const double TargetApoapsisMetres = 80_000.0;
    public const double KickAltitudeMetres = 600.0;
    /// <summary>The pitch programme reaches the horizon at this altitude: pitch = 90 deg times (1 - sqrt(altitude / this)).</summary>
    public const double HorizonAltitudeMetres = 45_000.0;
    public const double SteerDeadbandDegrees = 0.7;
    public const double SteerLeadSeconds = 1.2;
    /// <summary>The circularisation burn starts this many seconds before the apoapsis (the player reads the time to apoapsis off the orbit display).</summary>
    public const double BurnLeadSeconds = 8.0;
    private const double StageCooldownSeconds = 1.5;
    /// <summary>After the cut the orbit is coasted for this long (a little over one orbit) at <see cref="CoastWarp"/>, and must be unchanged.</summary>
    public const double StabilityCoastSeconds = 2_000.0;
    public const double CoastWarp = 100.0;
    public const double StabilityToleranceMetres = 1_000.0;
    private const double LogEverySeconds = 10.0;

    private enum Phase { Wait, Vertical, Turn, Coast, Circularise, Done }

    private readonly DemoFreePlaySession _session;
    private readonly Hud _hud;
    private readonly FlightInput _input;
    private readonly Action _finish;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private readonly Action<string> _log;
    private readonly double _atmosphereTopMetres;
    private readonly List<Dictionary<string, object?>> _samples = new();
    private readonly List<string> _events = new();
    private Phase _phase = Phase.Wait;
    private double _phaseStart;
    private double _lastStage = -100.0;
    private double _lastLog = -100.0;
    private double _prevPitchError = double.NaN, _prevYawError = double.NaN;
    private int _stagePresses;
    private int _keyFrames;
    private int _inputChanges;
    private FlightKeyState _previousKeys;
    private bool _sasPressed, _maxPressed, _launched;
    private bool _done;
    private bool _failed;
    private string? _failReason;
    private double? _finalApoapsis, _finalPeriapsis, _finalUt;
    private double _startUt;
    private double? _lastUt;
    private double _thrustDeltaV;
    private double _maxWarp = 1.0;
    private double _maxApoapsis;
    private bool _shot;
    private double _cutUt;
    private double? _cutApoapsis, _cutPeriapsis;
    private double? _coastedSeconds;

    /// <summary>True when the flight did not reach an orbit above the atmosphere (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    /// <summary>The warp rate the next step runs at (the warp keys set it through <see cref="FlightInput"/>).</summary>
    public double Rate => _input.Warp;

    /// <summary>The periapsis the flight must clear: the atmosphere top plus a margin.</summary>
    public double TargetPeriapsisMetres => _atmosphereTopMetres + 3_000.0;

    public AscentCheck(DemoFreePlaySession session, Hud hud, FlightInput input, Action finish, Action<string> saveShot, string outDir, Action<string> log)
    {
        _session = session;
        _hud = hud;
        _input = input;
        _finish = finish;
        _saveShot = saveShot;
        _outDir = outDir;
        _log = log;
        double top = 70_000.0;
        foreach (var body in session.World.Bodies)
        {
            if (body.Id == session.PadBodyId && body.AtmosphereTopAltitude is { } atmosphere)
                top = atmosphere;
        }
        _atmosphereTopMetres = top;
        _startUt = session.UniversalTime;
    }

    /// <summary>Reads the HUD, decides this frame's keys and hands them to the input code. Called before each step.</summary>
    public void DriveBeforeStep(double t)
    {
        // Plan 1671: the delta-v the engines actually gave (thrust over mass through the flight, at the pressure each burn was in, no losses taken off),
        // the number the editor's Ascent readout estimates beforehand.
        var ut = _session.UniversalTime;
        if (_lastUt is { } last && ut > last && _session.PrimaryPhysics is { Mass: > 0 } phys)
            _thrustDeltaV += _session.AppliedThrustNewtons / phys.Mass * (ut - last);
        _lastUt = ut;
        if (_done)
        {
            _input.Apply(default, Harness.FixedStepSeconds);
            return;
        }
        if (_session.BuildFlightHudSnapshot() is not { } hud)
        {
            _input.Apply(default, Harness.FixedStepSeconds);
            return;
        }

        var keys = new FlightKeyState();
        var altitude = hud.SeaLevelAltitudeMetres;
        var vertical = hud.VerticalSpeedMetresPerSecond;
        var speed = hud.SurfaceSpeedMetresPerSecond;

        if (_session.IsCrashed)
            Fail("the vessel crashed");

        switch (_phase)
        {
            case Phase.Wait:
                // The first frames: stability assist on (T, only if the HUD shows it off), full throttle (Z), then stage (Space).
                if (!_sasPressed)
                {
                    keys.ToggleStabilityAssist = !hud.StabilityAssistEnabled;
                    _sasPressed = true;
                }
                else if (!_maxPressed && t >= 0.2)
                {
                    keys.ThrottleMax = true;
                    _maxPressed = true;
                }
                else if (_maxPressed && !_launched && t >= 0.6)
                {
                    keys.Stage = true;
                    _launched = true;
                    _lastStage = t;
                    _stagePresses++;
                    Enter(Phase.Vertical, t, "liftoff");
                }
                break;
            case Phase.Vertical:
                if (altitude >= KickAltitudeMetres && speed >= 60.0)
                    Enter(Phase.Turn, t, $"pitch programme from {altitude:F0} m, {speed:F0} m/s");
                break;
            case Phase.Turn:
            {
                // The nose follows the pitch programme (a function of altitude) toward the east, by the keys; the throttle is cut at the target apoapsis.
                Steer(hud, PitchProgramme(altitude), ref keys);
                if (hud.ApoapsisAltitudeMetres is { } apoapsis && apoapsis >= TargetApoapsisMetres)
                {
                    keys.ThrottleCut = true;
                    PressHold(StabilityHoldMode.Prograde);
                    Enter(Phase.Coast, t, $"apoapsis {apoapsis:F0} m: throttle cut, prograde hold");
                }
                break;
            }
            case Phase.Coast:
            {
                // Warp up while there is time to the apoapsis, down again before it; the burn starts at BurnLeadSeconds to go.
                var gravity = 3.5316e12 / Math.Pow(600_000.0 + altitude, 2.0);
                var secondsToApoapsis = vertical > 0 ? vertical / gravity : 0.0;
                var target = WarpTarget(secondsToApoapsis, altitude);
                SteerWarp(target, ref keys);
                if (secondsToApoapsis < BurnLeadSeconds && vertical < 400.0)
                {
                    keys.WarpReset = true;
                    keys.ThrottleMax = true;
                    Enter(Phase.Circularise, t, $"burn at {secondsToApoapsis:F1} s to apoapsis, alt {altitude:F0} m");
                }
                break;
            }
            case Phase.Circularise:
                if (hud.PeriapsisAltitudeMetres >= TargetPeriapsisMetres)
                {
                    keys.ThrottleCut = true;
                    _cutUt = _session.UniversalTime;
                    _cutApoapsis = hud.ApoapsisAltitudeMetres;
                    _cutPeriapsis = hud.PeriapsisAltitudeMetres;
                    Enter(Phase.Done, t, $"periapsis {hud.PeriapsisAltitudeMetres:F0} m: throttle cut");
                }
                else if (hud.ApoapsisAltitudeMetres is { } ap && ap > TargetApoapsisMetres * 1.8)
                {
                    Fail($"apoapsis ran away to {ap:F0} m");
                }
                break;
            case Phase.Done:
                // The orbit must hold: coast under rails warp (the warp keys, up to 100x) for a bit more than one orbit, then read the elements again.
                SteerWarp(CoastWarp, ref keys);
                if (_session.UniversalTime - _cutUt >= StabilityCoastSeconds)
                    Complete(hud, t);
                break;
        }

        // Staging, as a player does it: when the stack's fuel bar of the stage that burns is empty, Space.
        if (_phase is Phase.Vertical or Phase.Turn or Phase.Circularise && t - _lastStage > StageCooldownSeconds && StageDue(hud))
        {
            keys.Stage = true;
            _lastStage = t;
            _stagePresses++;
            _events.Add($"t={t:F1}: stage (was {_session.CurrentStage}) at alt {altitude:F0} m");
        }

        if (!keys.Equals(_previousKeys))
            _inputChanges++;
        if (keys.Any)
            _keyFrames++;
        _previousKeys = keys;
        _input.Apply(keys, Harness.FixedStepSeconds);
        _maxWarp = Math.Max(_maxWarp, _input.Warp);
        if (hud.ApoapsisAltitudeMetres is { } a)
            _maxApoapsis = Math.Max(_maxApoapsis, a);

        if (t - _lastLog >= LogEverySeconds || _phaseChanged)
        {
            _lastLog = t;
            _phaseChanged = false;
            var line = $"t={t:F1} ut={_session.UniversalTime - _startUt:F1} {_phase} alt={altitude:F0} vz={vertical:F0} v={speed:F0} pitch={hud.PitchDegrees:F1} hdg={hud.HeadingDegrees:F1} "
                + $"hold={hud.ActiveHoldMode} sas={hud.StabilityAssistEnabled} view={hud.EffectiveViewMode} dirHold={hud.DirectionalHoldAvailable} "
                + $"ap={(hud.ApoapsisAltitudeMetres is { } x ? x.ToString("F0", CultureInfo.InvariantCulture) : "-")} pe={hud.PeriapsisAltitudeMetres:F0} thr={hud.Throttle:F2} tw={hud.ThrustToWeightRatio:F2} stage={_session.CurrentStage} warp={_input.Warp:F0}";
            _log("[Periapsis.Godot] ascent " + line);
            _samples.Add(new Dictionary<string, object?> { ["line"] = line });
        }
    }

    private bool _phaseChanged;

    private void Enter(Phase phase, double t, string why)
    {
        _phase = phase;
        _phaseStart = t;
        _phaseChanged = true;
        _events.Add($"t={t:F1}: {phase}: {why}");
    }

    private void Fail(string reason)
    {
        if (_failed)
            return;
        _failed = true;
        _failReason = reason;
        _events.Add("FAILED: " + reason);
        _log("[Periapsis.Godot] ascent FAILED: " + reason);
        Complete(_session.BuildFlightHudSnapshot(), double.NaN);
    }

    private void Complete(FlightHudSnapshot? hud, double t)
    {
        if (_done)
            return;
        _done = true;
        _finalApoapsis = hud?.ApoapsisAltitudeMetres;
        _finalPeriapsis = hud?.PeriapsisAltitudeMetres;
        _coastedSeconds = _cutUt > 0 ? _session.UniversalTime - _cutUt : null;
        _finalUt = _session.UniversalTime - _startUt;
        _saveShot(System.IO.Path.Combine(_outDir, "ascent-orbit.png"));
        _finish();
    }

    /// <summary>Called after the HUD was refreshed for this step: one early screenshot of the climb.</summary>
    public void Sample(double t)
    {
        if (!_shot && _phase == Phase.Turn && t - _phaseStart > 5.0)
        {
            _shot = true;
            _saveShot(System.IO.Path.Combine(_outDir, "ascent-climb.png"));
        }
    }

    // ---- what the player does with the navball -----------------------------------------------------------------------------------

    /// <summary>
    /// Steers the nose toward heading east at <paramref name="pitchDegrees"/> above the horizon with the pitch and yaw keys. The direction is
    /// taken in the navball frame (east, up, north) and the vessel's axes in that frame (the nose and the top, as the ball is drawn), and the error is
    /// the angle of the wanted direction around the nose's own axes. A key is held while the error predicted a short time ahead is outside the dead band,
    /// so the nose is let go before it arrives.
    /// </summary>
    private (double Pitch, double Yaw) Steer(FlightHudSnapshot hud, double pitchDegrees, ref FlightKeyState keys)
    {
        var radians = pitchDegrees * Math.PI / 180.0;
        var wanted = new Vec3(Math.Cos(radians), Math.Sin(radians), 0.0); // east, up, north
        var forward = hud.VesselForwardInFrame;
        var up = hud.VesselUpInFrame;
        var right = Vec3.Cross(up, forward);
        var pitchError = Math.Atan2(Vec3.Dot(wanted, up), Vec3.Dot(wanted, forward)) * 180.0 / Math.PI;
        var yawError = Math.Atan2(Vec3.Dot(wanted, right), Vec3.Dot(wanted, forward)) * 180.0 / Math.PI;
        var pitchRate = double.IsNaN(_prevPitchError) ? 0.0 : (pitchError - _prevPitchError) / Harness.FixedStepSeconds;
        var yawRate = double.IsNaN(_prevYawError) ? 0.0 : (yawError - _prevYawError) / Harness.FixedStepSeconds;
        _prevPitchError = pitchError;
        _prevYawError = yawError;
        var pitchPredicted = pitchError + pitchRate * SteerLeadSeconds;
        var yawPredicted = yawError + yawRate * SteerLeadSeconds;
        if (pitchPredicted > SteerDeadbandDegrees)
            keys.PitchNoseUp = true;
        else if (pitchPredicted < -SteerDeadbandDegrees)
            keys.PitchNoseDown = true;
        // The positive yaw key (D) swings the nose to the right (plan 278; before it swung left, and this script pressed the opposite key to work around it).
        if (yawPredicted > SteerDeadbandDegrees)
            keys.YawPositive = true;
        else if (yawPredicted < -SteerDeadbandDegrees)
            keys.YawNegative = true;
        return (pitchError, yawError);
    }

    /// <summary>The pitch above the horizon the nose is steered to at an altitude: 90 deg at the ground, the horizon at <see cref="HorizonAltitudeMetres"/>.</summary>
    private static double PitchProgramme(double altitudeMetres) =>
        90.0 * (1.0 - Math.Sqrt(Math.Clamp(altitudeMetres / HorizonAltitudeMetres, 0.0, 1.0)));

    /// <summary>Presses a stability-assist hold button on the HUD (its signal, so the real handler runs).</summary>
    private void PressHold(StabilityHoldMode mode)
    {
        _hud.Readouts!.HoldButton(mode).EmitSignal(BaseButton.SignalName.Pressed);
    }

    /// <summary>True when the fuel bar of a stage that has burning engines is empty: the stage that burns will not burn again.</summary>
    private bool StageDue(FlightHudSnapshot hud)
    {
        if (hud.StageStack is not { } rows)
            return false;
        var burning = rows.Where(r => r.BurningEngineCount > 0).ToList();
        if (burning.Count > 0)
            return burning.All(r => r.FuelFraction <= 0.003);
        // Nothing burns: stage while the throttle is up (an engine stage that is next), never into the chute stage.
        return hud.Throttle > 0.5 && hud.ThrustToWeightRatio < 0.05 && _session.CurrentStage > 0;
    }

    /// <summary>The warp rate wanted with this many seconds to the apoapsis: as high as leaves ten times the step to spare; 1x in the atmosphere's physics limit.</summary>
    private double WarpTarget(double secondsToApoapsis, double altitude)
    {
        var limit = secondsToApoapsis / 12.0;
        var best = 1.0;
        foreach (var rate in Periapsis.Sim.Time.TimeWarp.Steps)
        {
            if (rate <= limit && _session.ClampWarpRate(rate) >= rate - 1e-9)
                best = rate;
        }
        return altitude > _atmosphereTopMetres ? best : Math.Min(best, 4.0);
    }

    private int _warpWait;

    /// <summary>One warp-key press at a time toward <paramref name="target"/>.</summary>
    private void SteerWarp(double target, ref FlightKeyState keys)
    {
        if (_warpWait > 0)
        {
            _warpWait--;
            return;
        }
        var current = _input.Warp;
        // Plan 436: the physics rates are walked with the Alt modifier, the on-rails ones with the plain keys.
        keys.WarpPhysics = target <= TimeWarp.PhysicsMaxRate;
        if (target > current + 1e-9)
        {
            keys.WarpFaster = true;
            _warpWait = 10;
        }
        else if (target < current - 1e-9)
        {
            keys.WarpSlower = true;
            _warpWait = 10;
        }
    }

    // ---- report ----------------------------------------------------------------------------------------------------------------

    /// <summary>The report object for the JSON.</summary>
    public object Report()
    {
        var hud = _session.BuildFlightHudSnapshot();
        var held = _finalPeriapsis is { } fp && _cutPeriapsis is { } cp && _finalApoapsis is { } fa && _cutApoapsis is { } ca
            && Math.Abs(fp - cp) < StabilityToleranceMetres && Math.Abs(fa - ca) < StabilityToleranceMetres && _coastedSeconds is >= StabilityCoastSeconds - 1.0;
        var pass = !_failed && _done && _finalPeriapsis is { } pe && pe > _atmosphereTopMetres && held && hud?.Situation == VesselSituation.Orbiting;
        Failed |= !pass;
        return new Dictionary<string, object?>
        {
            ["atmosphereTopMetres"] = Math.Round(_atmosphereTopMetres, 1),
            ["deltaVDeliveredMetresPerSecond"] = Math.Round(_thrustDeltaV, 1),
            ["deltaVRemainingVacuumEnd"] = hud is { } h1 ? Math.Round(h1.CraftTotalDeltaV, 1) : null,
            ["deltaVFlownTotal"] = hud is { } h2 ? Math.Round(_thrustDeltaV + h2.CraftTotalDeltaV, 1) : null,
            ["finalApoapsisMetres"] = _finalApoapsis is { } a ? Math.Round(a, 1) : null,
            ["finalPeriapsisMetres"] = _finalPeriapsis is { } p ? Math.Round(p, 1) : null,
            ["flightSeconds"] = _finalUt is { } u ? Math.Round(u, 1) : null,
            ["inputLogLength"] = _inputChanges,
            ["framesWithAKeyDown"] = _keyFrames,
            ["stagePresses"] = _stagePresses,
            ["maxWarp"] = _maxWarp,
            ["maxApoapsisMetres"] = Math.Round(_maxApoapsis, 1),
            ["atCutoff"] = new Dictionary<string, object?>
            {
                ["apoapsisMetres"] = _cutApoapsis is { } ca2 ? Math.Round(ca2, 1) : null,
                ["periapsisMetres"] = _cutPeriapsis is { } cp2 ? Math.Round(cp2, 1) : null,
            },
            ["coastedSecondsAfterCutoff"] = _coastedSeconds is { } cs ? Math.Round(cs, 1) : null,
            ["orbitHeldWithinMetres"] = StabilityToleranceMetres,
            ["orbitHeld"] = held,
            ["failReason"] = _failReason,
            ["currentStageEnd"] = _session.CurrentStage,
            ["situationEnd"] = hud?.Situation.ToString(),
            ["events"] = _events,
            ["samples"] = _samples,
            ["pass"] = pass,
        };
    }
}
