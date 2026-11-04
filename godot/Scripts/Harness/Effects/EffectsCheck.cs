// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Model;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The effects scenarios (plan 277): <c>plumes</c> (Kerbal X flown to 30 km by the ascent script, the plume count against the firing nozzles every frame,
/// the regime switch altitude, the plume stopping at the ground on the pad), <c>smoke</c> (the puff count while burning, paused, and under warp) and
/// <c>rcs</c> (a translate key against the puffs on the thrusters the session fires). Every number comes from the drawn nodes and is compared with the
/// snapshot, the session or an independent count, never with the code under test alone.
/// </summary>
public sealed class EffectsCheck
{
    public const string PlumesScenario = "plumes";
    public const string SmokeScenario = "smoke";
    public const string RcsScenario = "rcs";

    /// <summary>
    /// What Unity's centre nozzle plume measured on the pad in its first frames, metres (plan 277: <c>Physics.RaycastAll</c> from the exit, the ray hitting
    /// the launch pad's ground collider 4.5 to 4.7 m below). The Godot first-frame length must lie within 10 percent of it (the owner's rule for a match).
    /// </summary>
    public const double UnityCentreOnPadMetres = 4.6;

    /// <summary>The altitude the plumes scenario flies to before it ends.</summary>
    public const double PlumesEndAltitudeMetres = 30_000.0;

    /// <summary>The smoke scenario's phases (scenario seconds): burn until <see cref="SmokePauseAt"/>, pause two seconds, smoke alone at warp 1 and at warp 4 for a second each, resume.</summary>
    public const double SmokeStageAt = 1.0, SmokePauseAt = 6.0, SmokePauseSeconds = 2.0, SmokeWarpSeconds = 1.0, SmokeEnd = 12.0;

    /// <summary>The rcs scenario's timeline (scenario seconds): settle, RCS on, translate right, release, translate up, release.</summary>
    public const double RcsOnAt = 1.0, RcsRightFrom = 1.6, RcsRightTo = 3.0, RcsUpFrom = 4.0, RcsUpTo = 5.4, RcsEnd = 6.5;

    public const double SmokeScenarioSeconds = SmokeEnd;
    public const double RcsScenarioSeconds = RcsEnd;

    private readonly string _scenario;
    private readonly DemoFreePlaySession _session;
    private readonly VesselNodes _vessel;
    private readonly SmokeNodes _smoke;
    private readonly RcsPuffNodes _rcs;
    private readonly FlightInput _input;
    private readonly OrbitCamera? _camera;
    private readonly Action _finish;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private readonly AscentCheck? _ascent;
    private PlumeCensus? _census;
    private static readonly bool CensusOnly = System.Environment.GetEnvironmentVariable("PERIAPSIS_PLUME_CENSUS_ONLY") == "1";
    private (PlumeNodes.Plume Plume, int Frames)? _swivelShot;
    private object? _swivelReport;
    private readonly List<string> _notes = new();
    private readonly List<string> _shots = new();
    private readonly Dictionary<string, int> _nozzleCountCache = new(StringComparer.Ordinal);

    // plumes
    private int _framesChecked, _countMismatchFrames, _maxPlumes, _maxExpected;
    private double? _bloomAltitude, _bloomPressure, _lastDenseAltitude, _lastDensePressure;
    private bool _regimeInconsistent;
    private int _padFramesChecked, _padClipViolations, _padClippedFrames;
    private double _padMinClearance = double.PositiveInfinity;
    private int _padPlumeSamples;
    private readonly List<Dictionary<string, object?>> _regimeSamples = new();
    private readonly List<object> _padPlumes = new();
    private double _nextRegimeSample;
    private readonly HashSet<string> _shotsTaken = new();
    private string? _pendingShot;
    private int _shotWait;
    private (double Distance, double Pitch)? _savedCamera;
    private double _ignitionTime = double.NaN;
    private double _lastFrameAltitude;
    // plan 301: each nozzle's own pressure against the vessel's, and the centre nozzle's length on the pad over the first two seconds
    private int _pressureSamples, _pressureRegimeDiffers;
    private double _pressureMaxRelative, _pressureMaxLengthRelative;
    private readonly List<object> _centreTrace = new();
    private double? _centreFirstLength;
    private double _maxAltitude;

    // smoke
    private int _burnCount, _burnPeak;
    private int _pausedCountStart = -1;
    private long _pausedEmittedStart = -1;
    private int _pausedFrames, _pausedGrowthFrames, _pausedEmissionFrames;
    private long _warp1Emitted, _warp4Emitted;
    private long _phaseEmittedStart;
    private int _afterResumeCountStart, _afterResumeCountEnd = -1;
    private bool _stageRequested;
    private readonly List<(double T, int Count)> _smokeTrace = new();
    private readonly List<object> _cloudTrace = new();
    private long _cloudProbeStart = -1, _cloudProbeEnd = -1;

    // rcs
    private bool _rcsOnPressed;
    private readonly List<Dictionary<string, object?>> _rcsPhases = new();
    private Dictionary<string, object?>? _rcsRightPhase, _rcsUpPhase;
    private int _rcsDirectionMismatches, _rcsSetMismatchFrames, _rcsFramesFiring, _rcsGlowChannels;
    private double _rcsGlowMax;
    private int _rcsGlowLitMax;
    private int _rcsStrayBeforeOn = -1;
    private int _rcsThrusterCount = -1, _rcsDirectional = -1;
    private HashSet<int>? _rightTranslation, _upTranslation;
    private List<double>? _rightNet, _upNet;
    private double _rcsReleaseCheckedAt = double.NaN;
    private int _rcsAfterRelease = -1, _rcsFiringAfterRelease = -1;
    private bool _rcsAfterReleaseMatches;
    private int _rcsMissingTranslation;

    /// <summary>True when a measurement failed (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    /// <summary>Whether <paramref name="scenario"/> is one of the effects scenarios.</summary>
    public static bool IsEffectsScenario(string? scenario) => scenario is PlumesScenario or SmokeScenario or RcsScenario;

    /// <summary>The warp the next session step runs at (the ascent script's warp keys, 1 for the others).</summary>
    public double Rate => _ascent?.Rate ?? 1.0;

    /// <summary>False while the smoke scenario holds the session still (the pause and the smoke-only warp phases).</summary>
    public bool StepSession { get; private set; } = true;

    /// <summary>The smoke is paused this frame.</summary>
    public bool SmokePaused { get; private set; }

    /// <summary>The warp the smoke runs at this frame.</summary>
    public double SmokeWarp { get; private set; } = 1.0;

    /// <summary>
    /// While set, the smoke is given this radar altitude instead of the vessel's: a probe of the launch cloud path (the plumes are clipped to a few metres on the
    /// pad and the radar altitude there is 13.7 m, so the pad itself raises no cloud under the shared rule).
    /// </summary>
    public double? RadarOverride { get; private set; }

    /// <summary>True for the plumes scenario once it has flown high enough.</summary>
    public bool Done { get; private set; }

    public EffectsCheck(string scenario, DemoFreePlaySession session, VesselNodes vessel, SmokeNodes smoke, RcsPuffNodes rcs, Hud hud, FlightInput input,
        OrbitCamera? camera, Action finish, Action<string> saveShot, string outDir, Action<string> log)
    {
        _scenario = scenario;
        _session = session;
        _vessel = vessel;
        _smoke = smoke;
        _rcs = rcs;
        _input = input;
        _camera = camera;
        _finish = finish;
        _saveShot = saveShot;
        _outDir = outDir;
        if (scenario == PlumesScenario)
            _ascent = new AscentCheck(session, hud, input, () => { }, _ => { }, outDir, log);
    }

    // ---- driving -------------------------------------------------------------------------------------------

    /// <summary>The keys and controls of this frame; called before each step.</summary>
    public void DriveBeforeStep(double t)
    {
        switch (_scenario)
        {
            case PlumesScenario:
                _ascent!.DriveBeforeStep(t);
                break;
            case SmokeScenario:
                DriveSmoke(t);
                break;
            case RcsScenario:
                DriveRcs(t);
                break;
        }
    }

    private void DriveSmoke(double t)
    {
        // Full throttle from the start (the keys' own path: FlightInput.Apply), one stage request at SmokeStageAt.
        var stage = !_stageRequested && t >= SmokeStageAt;
        if (stage)
            _stageRequested = true;
        var keys = new FlightKeyState { ThrottleMax = t < 0.05, Stage = stage };
        _input.Apply(keys, Harness.FixedStepSeconds);

        // Phases of the session and of the smoke clock.
        var pausing = t >= SmokePauseAt && t < SmokePauseAt + SmokePauseSeconds;
        var warp1 = t >= SmokePauseAt + SmokePauseSeconds && t < SmokePauseAt + SmokePauseSeconds + SmokeWarpSeconds;
        var warp4 = t >= SmokePauseAt + SmokePauseSeconds + SmokeWarpSeconds && t < SmokePauseAt + SmokePauseSeconds + 2.0 * SmokeWarpSeconds;
        // The launch cloud probe: a few frames just before the end, the smoke is told the ground is 4 m below the plumes.
        RadarOverride = t >= SmokeEnd - 0.6 && t < SmokeEnd - 0.4 ? 4.0 : null;
        StepSession = !(pausing || warp1 || warp4);
        SmokePaused = pausing;
        SmokeWarp = warp4 ? 4.0 : 1.0;
    }

    /// <summary>Plan 370: <c>PERIAPSIS_RCS_LOOK=&lt;metres&gt;</c> takes the rcs pictures from that distance and adds a yaw and roll picture ("turn").</summary>
    private static readonly double RcsLookDistance = double.TryParse(System.Environment.GetEnvironmentVariable("PERIAPSIS_RCS_LOOK"),
        System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var look) ? look : 0.0;

    private void DriveRcs(double t)
    {
        var keys = new FlightKeyState
        {
            ToggleRcs = !_rcsOnPressed && t >= RcsOnAt,
            TranslateRightPositive = t >= RcsRightFrom && t < RcsRightTo,
            TranslateUpPositive = t >= RcsUpFrom && t < RcsUpTo,
            // Plan 370 look mode: a yaw and a roll at the end, for the rotation picture.
            YawPositive = RcsLookDistance > 0.0 && t >= RcsUpTo + 0.1 && t < RcsEnd - 0.1,
            RollPositive = RcsLookDistance > 0.0 && t >= RcsUpTo + 0.1 && t < RcsEnd - 0.1,
        };
        if (keys.ToggleRcs)
            _rcsOnPressed = true;
        _input.Apply(keys, Harness.FixedStepSeconds);
    }

    // ---- sampling ------------------------------------------------------------------------------------------

    /// <summary>Reads the drawn nodes after the frame's pose and effects update.</summary>
    public void Sample(RenderFrameSnapshot frame, double t)
    {
        switch (_scenario)
        {
            case PlumesScenario:
                (_census ??= new PlumeCensus(_vessel, _camera, _saveShot, _outDir)).Step();
                SamplePlumes(frame, t);
                break;
            case SmokeScenario:
                SampleSmoke(t);
                break;
            case RcsScenario:
                SampleRcs(t);
                break;
        }
        TickShot();
    }

    private IEnumerable<PlumeNodes.Plume> VisiblePlumes() =>
        _vessel.Plumes.Where(p => p is not null).SelectMany(p => p!.Nozzles).Where(p => p.Visible && p.Node.IsVisibleInTree());

    /// <summary>
    /// The nozzles of a part counted from the parsed model, not from the nodes the head built: the nodes of the model object tree that carry the
    /// engine's thrust transform name (one when the engine names none, or the model has none of that name).
    /// </summary>
    private int NozzlesOf(int partIndex)
    {
        if (_vessel.PartDefinitionAt(partIndex) is not { } def || !ExhaustRules.HasEngineModule(def))
            return 0;
        if (_nozzleCountCache.TryGetValue(def.Name, out var cached))
            return cached;
        var count = 1;
        var name = ExhaustRules.ThrustVectorTransformName(def);
        if (!string.IsNullOrEmpty(name) && _vessel.ModelExtractFor(def.Name)?.RootObject is { } root)
        {
            var found = CountNamed(root, name);
            if (found > 0)
                count = found;
        }
        _nozzleCountCache[def.Name] = count;
        return count;
    }

    private static int CountNamed(ObjectNode node, string name)
    {
        var n = node.Name == name ? 1 : 0;
        foreach (var child in node.Children)
            n += CountNamed(child, name);
        return n;
    }

    private void SamplePlumes(RenderFrameSnapshot frame, double t)
    {
        if (frame.Vessels.Count == 0 || frame.Vessels[0].Parts is not { } parts || _session.BuildFlightHudSnapshot() is not { } hud)
            return;
        var throttle = _session.CurrentControls.Throttle;
        var expected = 0;
        for (var i = 0; i < parts.Count; i++)
        {
            if (parts[i].EngineRunning && throttle > ExhaustRules.MinThrottle)
                expected += NozzlesOf(i);
        }
        var visible = VisiblePlumes().ToList();
        _maxPlumes = Math.Max(_maxPlumes, visible.Count);
        _maxExpected = Math.Max(_maxExpected, expected);
        if (visible.Count > 0 && double.IsNaN(_ignitionTime))
            _ignitionTime = t;
        // The count must equal the firing nozzles at every frame, including the frames where the stage burns out and the next lights.
        _framesChecked++;
        if (visible.Count != expected)
            _countMismatchFrames++;

        var altitude = hud.SeaLevelAltitudeMetres;
        var pressure = _session.PrimaryAmbientPressureAtm;
        _lastFrameAltitude = altitude;
        _maxAltitude = Math.Max(_maxAltitude, altitude);
        if (visible.Count > 0)
        {
            var regime = visible[0].Parameters.Regime;
            if (regime != ExhaustRules.RegimeAt(pressure))
                _regimeInconsistent = true;
            if (regime == PlumeRegime.Dense)
            {
                _lastDenseAltitude = altitude;
                _lastDensePressure = pressure;
            }
            else if (_bloomAltitude is null && _lastDenseAltitude is not null)
            {
                _bloomAltitude = altitude;
                _bloomPressure = pressure;
            }
            if (altitude >= _nextRegimeSample)
            {
                _nextRegimeSample = altitude + 1000.0;
                var p = visible[0].Parameters;
                _regimeSamples.Add(new Dictionary<string, object?>
                {
                    ["altitudeMetres"] = Round(altitude, 1),
                    ["pressureAtm"] = Round(pressure, 5),
                    ["regime"] = p.Regime.ToString(),
                    ["spread"] = Round(p.Spread, 4),
                    ["diamondStrength"] = Round(p.DiamondStrength, 4),
                    ["lengthMetres"] = Round(visible[0].LengthMetres, 3),
                    ["plumes"] = visible.Count,
                });
            }
        }

        foreach (var plume in visible)
        {
            var height = (plume.ExitWorld - _vessel.Root.GlobalPosition).Dot(_vessel.RadialUpProvider?.Invoke() ?? Vector3.Up);
            var own = _session.PrimaryAmbientPressureAtmAbove(height);
            _pressureSamples++;
            if (pressure > 1e-9)
                _pressureMaxRelative = Math.Max(_pressureMaxRelative, Math.Abs(own - pressure) / pressure);
            if (ExhaustRules.RegimeAt(own) != ExhaustRules.RegimeAt(pressure))
                _pressureRegimeDiffers++;
            var a = ExhaustRules.EvaluateFromThrust(plume.Style, plume.MaxThrustNewtons, plume.Throttle, true, own).LengthMetres;
            var b = plume.Parameters.LengthMetres;
            if (b > 1e-9)
                _pressureMaxLengthRelative = Math.Max(_pressureMaxLengthRelative, Math.Abs(a - b) / b);
        }

        // The centre engine's plume (the widest nozzle) on the pad over the first two seconds after ignition (plan 301).
        if (visible.Count > 0 && !double.IsNaN(_ignitionTime) && t - _ignitionTime <= 2.0 && hud.RadarAltitudeMetres < 60.0)
        {
            var centre = visible.OrderByDescending(v => v.NozzleRadiusMetres).First();
            _centreFirstLength ??= centre.LengthMetres;
            _centreTrace.Add(new { t = Round(t - _ignitionTime, 3), radar = Round(hud.RadarAltitudeMetres, 2), groundDistance = Round(centre.GroundDistanceMetres, 2), length = Round(centre.LengthMetres, 2) });
        }

        // On the pad: no visible plume may be longer than the distance to the first drawn surface below its bell, or the stub of two radii.
        if (visible.Count > 0 && hud.RadarAltitudeMetres < 60.0 && (_vessel.PlumeGroundProbe ?? _vessel.GroundProbe) is { } probe)
        {
            _padFramesChecked++;
            if (_padFramesChecked == 3 || _padFramesChecked == 60)
                _padPlumes.Add(new { frame = _padFramesChecked, radar = Round(hud.RadarAltitudeMetres, 2), plumes = visible.Select(v => new { radius = Round(v.NozzleRadiusMetres, 3), unclipped = Round(v.Parameters.LengthMetres, 2), length = Round(v.LengthMetres, 2), groundDistance = Round(v.GroundDistanceMetres, 2), exitBelowCom = Round((v.ExitWorld - _vessel.Root.GlobalPosition).Dot(_vessel.RadialUpProvider?.Invoke() ?? Vector3.Up), 2) }).ToList() });
            foreach (var plume in visible)
            {
                if (probe(plume.ExitWorld, plume.ExhaustWorld) is not { } hit)
                    continue;
                _padPlumeSamples++;
                var toDeck = (hit - plume.ExitWorld).Length();
                var allowed = Math.Max(toDeck, 2.0 * plume.NozzleRadiusMetres);
                _padMinClearance = Math.Min(_padMinClearance, allowed - plume.LengthMetres);
                if (plume.LengthMetres > allowed + 1e-3)
                    _padClipViolations++;
                if (plume.LengthMetres < plume.Parameters.LengthMetres - 1e-6)
                    _padClippedFrames++;
            }
        }

        PlaceSwivelCamera();
        ScheduleShots(t, altitude, hud.RadarAltitudeMetres);
        // Plan 385: PERIAPSIS_PLUME_CENSUS_ONLY=1 ends the run as soon as the census and its galleries are done (no ascent), for the nozzle and gimbal measurements.
        if (CensusOnly && _census is { Finished: true } && !Done)
        {
            Done = true;
            _finish();
        }
        if (altitude >= PlumesEndAltitudeMetres && !Done && !CensusOnly)
        {
            Done = true;
            _finish();
        }
    }

    private void ScheduleShots(double t, double altitude, double radar)
    {
        // Every shot is taken a few frames after the camera is placed, so the viewport holds the new view.
        if (_pendingShot is not null || _camera is null || _swivelShot is not null)
            return;
        if (!_shotsTaken.Contains("pad") && !double.IsNaN(_ignitionTime) && t >= _ignitionTime + 1.2 && radar < 40.0)
            Shot("pad", 45.0, 6.0);
        else if (!_shotsTaken.Contains("dense") && altitude >= 1_500.0)
            Shot("dense", 60.0, 8.0);
        else if (!_shotsTaken.Contains("bloom") && _bloomAltitude is { } bloom && altitude >= bloom + 500.0)
            Shot("bloom", 60.0, 8.0);
        else if (!_shotsTaken.Contains("swivel") && altitude >= 1_000.0 && SwivelPlume() is { } swivel)
            SwivelShot(swivel);
        else if (!_shotsTaken.Contains("vacuum") && altitude >= 29_000.0)
            Shot("vacuum", 60.0, 8.0);
    }

    /// <summary>A visible plume of a swivel engine (<c>liquidEngine2</c>, plan 322), or null.</summary>
    private PlumeNodes.Plume? SwivelPlume() =>
        VisiblePlumes().FirstOrDefault(p => p.Throttle > 0.99 && p.ThrustNode.GetParent() is { } n && HolderName(p.ThrustNode) == "liquidEngine2");

    private string HolderName(Node3D node)
    {
        Node? current = node;
        while (current is not null && current.GetParent() is { } up && !ReferenceEquals(up, _vessel.Root))
            current = up;
        return current?.Name.ToString() ?? "";
    }

    /// <summary>The close-up of the swivel engine at full throttle: from the side, level with the bell exit, the camera held by the free view for a few frames.</summary>
    private void SwivelShot(PlumeNodes.Plume plume)
    {
        if (_camera is null)
            return;
        _shotsTaken.Add("swivel");
        _swivelShot = (plume, 4);
    }

    private void PlaceSwivelCamera()
    {
        if (_swivelShot is not { } shot || _camera is null)
            return;
        var up = (_vessel.RadialUpProvider?.Invoke() ?? Vector3.Up).Normalized();
        var plume = shot.Plume;
        var down = plume.ExhaustWorld;
        var side = up.Cross(_vessel.Root.GlobalBasis * GodotFrames.Direction(Periapsis.Sim.Math.Vec3.UnitX)).Normalized();
        if (side.LengthSquared() < 0.5)
            side = up.Cross(Vector3.Right).Normalized();
        // The swivel's own side: the camera looks at the bell exit and the first part of the plume from 5 m out, level with the exit.
        var focus = plume.ExitWorld + down * (float)(plume.LengthMetres * 0.3);
        _camera.SetFreeView(focus + side * 5.0f + down * 0.0f, focus, up);
        if (--shot.Frames > 0)
        {
            _swivelShot = shot;
            return;
        }
        var path = System.IO.Path.Combine(_outDir, "effects-plumes-swivel.png");
        _saveShot(path);
        _shots.Add(path);
        _swivelReport = new { throttle = Round(plume.Throttle, 3), baseRadius = Round(plume.Node.GlobalTransform.Basis.X.Length(), 3), length = Round(plume.LengthMetres, 2), measured = plume.BellMeasured, pressureAtm = Round(plume.Parameters.PressureAtm, 3) };
        _swivelShot = null;
        _camera.ClearFreeView();
    }

    private void Shot(string name, double distance, double pitch)
    {
        if (_camera is null)
            return;
        _shotsTaken.Add(name);
        _pendingShot = name;
        _shotWait = 3;
        _savedCamera = (_camera.Distance, _camera.PitchDegrees);
        _camera.Distance = distance;
        _camera.PitchDegrees = pitch;
        if (RcsLookDistance > 0.0 && double.TryParse(System.Environment.GetEnvironmentVariable("PERIAPSIS_RCS_YAW"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var yaw))
            _camera.YawDegrees = yaw;
    }

    private void TickShot()
    {
        if (_pendingShot is null)
            return;
        if (--_shotWait > 0)
            return;
        var path = System.IO.Path.Combine(_outDir, $"effects-{_scenario}-{_pendingShot}.png");
        _saveShot(path);
        _shots.Add(path);
        _pendingShot = null;
        if (_savedCamera is { } saved && _camera is not null)
        {
            _camera.Distance = saved.Distance;
            _camera.PitchDegrees = saved.Pitch;
        }
    }

    private void SampleSmoke(double t)
    {
        var count = _smoke.Count;
        if (t >= SmokeStageAt && t < SmokeStageAt + 3.0 && Math.Abs(t * 10.0 - Math.Round(t * 10.0)) < 0.09)
        {
            var c = _smoke.LastCloud;
            _cloudTrace.Add(new { t = Math.Round(t, 2), radar = Round(c.Radar, 2), reach = Round(c.Reach, 2), strength = Round(c.Strength, 3), rate = Round(c.Rate, 2), cloudTotal = _smoke.CloudEmittedTotal, plumes = VisiblePlumes().Count() });
        }
        if (t >= 0.0 && Math.Abs(t - Math.Round(t * 2.0) / 2.0) < Harness.FixedStepSeconds * 0.5)
            _smokeTrace.Add((Math.Round(t, 2), count));
        if (t < SmokePauseAt)
        {
            _burnCount = count;
            _burnPeak = Math.Max(_burnPeak, count);
            _phaseEmittedStart = _smoke.Emitted;
        }
        if (SmokePaused)
        {
            // Paused: every frame the count and the emitted total must be what they were the frame the pause began.
            if (_pausedCountStart < 0)
            {
                _pausedCountStart = count;
                _pausedEmittedStart = _smoke.Emitted;
                if (_camera is not null && _pendingShot is null)
                    Shot("paused", 170.0, 4.0);
            }
            _pausedFrames++;
            if (count != _pausedCountStart)
                _pausedGrowthFrames++;
            if (_smoke.Emitted != _pausedEmittedStart || _smoke.LastStepSeconds != 0.0)
                _pausedEmissionFrames++;
        }
        var warp1Start = SmokePauseAt + SmokePauseSeconds;
        var warp4Start = warp1Start + SmokeWarpSeconds;
        var warpEnd = warp4Start + SmokeWarpSeconds;
        if (Math.Abs(t - warp1Start) < Harness.FixedStepSeconds * 0.5)
            _phaseEmittedStart = _smoke.Emitted;
        if (Math.Abs(t - warp4Start) < Harness.FixedStepSeconds * 0.5)
        {
            _warp1Emitted = _smoke.Emitted - _phaseEmittedStart;
            _phaseEmittedStart = _smoke.Emitted;
        }
        if (Math.Abs(t - warpEnd) < Harness.FixedStepSeconds * 0.5)
        {
            _warp4Emitted = _smoke.Emitted - _phaseEmittedStart;
            _afterResumeCountStart = count;
        }
        if (t >= SmokeEnd - 0.5 * Harness.FixedStepSeconds)
            _afterResumeCountEnd = count;
        if (RadarOverride is not null && _cloudProbeStart < 0)
            _cloudProbeStart = _smoke.CloudEmittedTotal;
        if (RadarOverride is null && _cloudProbeStart >= 0 && _cloudProbeEnd < 0)
            _cloudProbeEnd = _smoke.CloudEmittedTotal;
        if (t >= SmokeEnd - 0.4 && _pendingShot is null && !_shotsTaken.Contains("cloud") && _camera is not null)
            Shot("cloud", 60.0, 5.0);
        else if (t >= 5.9 && _pendingShot is null && !_shotsTaken.Contains("burn") && _camera is not null)
            Shot("burn", SmokeLookDistance > 0.0 ? SmokeLookDistance : 170.0, SmokeLookDistance > 0.0 ? 10.0 : 4.0);
    }

    /// <summary>Plan 1444: <c>PERIAPSIS_SMOKE_LOOK=&lt;metres&gt;</c> takes the smoke scenario's burn picture from that close (the engine's own particles, a modded engine's glow), 170 m by default.</summary>
    private static readonly double SmokeLookDistance = double.TryParse(System.Environment.GetEnvironmentVariable("PERIAPSIS_SMOKE_LOOK"),
        System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var smokeLook) ? smokeLook : 0.0;

    private void SampleRcs(double t)
    {
        if (_session.LastRcsThrusters is { } thrusters && _rcsThrusterCount < 0)
        {
            _rcsThrusterCount = thrusters.Count;
            _rcsDirectional = thrusters.Count(th => th.Direction.SqrMagnitude > 1e-6);
        }
        var firingNow = _rcs.FiringThrusters.ToList();
        var active = _rcs.ActiveThrusters.ToList();
        // Plan 1447: the RCS emissive (ModuleRCSEmissive) channels: the largest position any of them reached, and how many there are.
        foreach (var glowNodes in _vessel.Glows)
        {
            if (glowNodes is null)
                continue;
            // Plan 1452: one channel per nozzle; the ones with a nozzle object of the model behind them (a surface slot reads them), and how many glow at once.
            var matched = glowNodes.Slots.SelectMany(s => s.Sources.Select(x => x.Channel)).Where(c => c.Spec.ScalarId?.StartsWith(Periapsis.Data.Parts.ModuleScalarIds.RcsThrust, StringComparison.Ordinal) == true).Distinct().Count();
            var lit = 0;
            foreach (var channel in glowNodes.Glow.Channels)
            {
                if (channel.Spec.ScalarId?.StartsWith(Periapsis.Data.Parts.ModuleScalarIds.RcsThrust, StringComparison.Ordinal) != true)
                    continue;
                if (channel.Position > 0.01)
                    lit++;
                _rcsGlowMax = Math.Max(_rcsGlowMax, channel.Position);
            }
            if (lit > 0 || matched > 0)
                _rcsGlowChannels = Math.Max(_rcsGlowChannels, matched);
            _rcsGlowLitMax = Math.Max(_rcsGlowLitMax, lit);
        }
        if (t < RcsOnAt)
        {
            _rcsStrayBeforeOn = Math.Max(_rcsStrayBeforeOn, active.Count);
            return;
        }

        var inRight = t >= RcsRightFrom + 0.1 && t < RcsRightTo;
        var inUp = t >= RcsUpFrom + 0.1 && t < RcsUpTo;
        if (inRight || inUp)
        {
            // The thrusters the session fired on the step just taken, from its own duty arrays.
            var duty = RcsPuffRules.CombineDuty(_session.LastRcsTranslationFiringThrusters, _session.LastRcsTorqueFiringThrusters,
                _session.LastRcsThrusters?.Count ?? 0);
            var expected = new HashSet<int>();
            for (var i = 0; i < duty.Length; i++)
            {
                if (RcsPuffRules.IsFiring(duty[i]) && _rcs.ShouldDraw(i, duty[i]))
                    expected.Add(i);
            }
            var actual = new HashSet<int>(firingNow);
            if (!expected.SetEquals(actual))
                _rcsSetMismatchFrames++;
            if (expected.Count > 0)
                _rcsFramesFiring++;

            // Each streak runs from its nozzle against the push (plan 150): the world direction of the streak against the thruster's push direction.
            var thrustersList = _session.LastRcsThrusters;
            foreach (var index in actual)
            {
                if (thrustersList is null || index >= thrustersList.Count || _rcs.StreakOf(index) is not { } streak)
                    continue;
                var pushWorld = _vessel.Root.GlobalBasis * GodotFrames.Direction(thrustersList[index].Direction);
                var streakDir = (streak.End - streak.Start).Normalized();
                if (pushWorld.LengthSquared() > 1e-9 && streakDir.Dot(pushWorld.Normalized()) > -0.999)
                    _rcsDirectionMismatches++;
            }

            var record = _rcsPhases.Count == 0 || (string)_rcsPhases[^1]["phase"]! != (inRight ? "right" : "up") ? null : _rcsPhases[^1];
            if (record is null)
            {
                record = new Dictionary<string, object?> { ["phase"] = inRight ? "right" : "up" };
                _rcsPhases.Add(record);
            }
            record["firing"] = expected.OrderBy(i => i).ToList();
            record["puffs"] = actual.OrderBy(i => i).ToList();
            record["count"] = actual.Count;
            // The translation part alone, from the session's translation duty (the torque duty of the stability assist fires thrusters too): the
            // net push of those thrusters says which way the command moved the craft, independent of how the puffs were drawn.
            var translation = _session.LastRcsTranslationFiringThrusters ?? new double[duty.Length];
            var translationSet = new HashSet<int>();
            for (var i = 0; i < translation.Length; i++)
            {
                if (RcsPuffRules.IsFiring(translation[i]))
                    translationSet.Add(i);
            }
            // Every thruster that fires for the translation must have a puff (the puffs are the larger of translation and torque duty).
            foreach (var index in translationSet)
            {
                if (!actual.Contains(index))
                    _rcsMissingTranslation++;
            }
            record["translationFiring"] = translationSet.OrderBy(i => i).ToList();
            var net = NetPush(translationSet, translation);
            record["netTranslationPush"] = net;
            if (inRight)
            {
                _rightTranslation = translationSet;
                _rightNet = net;
                _rcsRightPhase = record;
            }
            else
            {
                _upTranslation = translationSet;
                _upNet = net;
                _rcsUpPhase = record;
            }
            if (inRight && t >= RcsRightTo - 0.3 && _camera is not null && !_shotsTaken.Contains("right"))
            {
                _shotsTaken.Add("right");
                Shot("right", RcsLookDistance > 0.0 ? RcsLookDistance : 14.0, 20.0);
            }
        }

        if (RcsLookDistance > 0.0 && t >= RcsEnd - 0.4 && _camera is not null && !_shotsTaken.Contains("turn"))
        {
            _shotsTaken.Add("turn");
            Shot("turn", RcsLookDistance, 20.0);
        }

        // After the key is released the translation puffs are gone within their lifetime plus a frame: the thrusters with a puff are then
        // exactly the ones the session still fires (the stability assist's torque), no more.
        if (t >= RcsRightTo + RcsPuffRules.PuffSeconds + 0.1 && t < RcsUpFrom && double.IsNaN(_rcsReleaseCheckedAt))
        {
            _rcsReleaseCheckedAt = t;
            var duty = RcsPuffRules.CombineDuty(_session.LastRcsTranslationFiringThrusters, _session.LastRcsTorqueFiringThrusters,
                _session.LastRcsThrusters?.Count ?? 0);
            var firing = new HashSet<int>();
            for (var i = 0; i < duty.Length; i++)
            {
                if (RcsPuffRules.IsFiring(duty[i]) && _rcs.ShouldDraw(i, duty[i]))
                    firing.Add(i);
            }
            _rcsAfterRelease = active.Count;
            _rcsFiringAfterRelease = firing.Count;
            _rcsAfterReleaseMatches = firing.SetEquals(active);
        }
    }

    private List<double>? NetPush(HashSet<int> firing, double[] duty)
    {
        if (_session.LastRcsThrusters is not { } thrusters)
            return null;
        double x = 0, y = 0, z = 0;
        foreach (var i in firing)
        {
            if (i >= thrusters.Count)
                continue;
            var d = thrusters[i].Direction;
            x += d.X * duty[i];
            y += d.Y * duty[i];
            z += d.Z * duty[i];
        }
        var length = Math.Sqrt(x * x + y * y + z * z);
        return length < 1e-9 ? null : new List<double> { Round(x / length, 3)!.Value, Round(y / length, 3)!.Value, Round(z / length, 3)!.Value };
    }

    // ---- report --------------------------------------------------------------------------------------------

    /// <summary>The effects part of the JSON report, and the verdict.</summary>
    public object Report() => _scenario switch
    {
        PlumesScenario => ReportPlumes(),
        SmokeScenario => ReportSmoke(),
        _ => ReportRcs(),
    };

    private object ReportPlumes()
    {
        var fails = new List<string>();
        if (_countMismatchFrames > 0)
            fails.Add($"plume count differed from the firing nozzles on {_countMismatchFrames} of {_framesChecked} frames");
        if (_maxPlumes == 0)
            fails.Add("no plume was ever drawn");
        if (_padFramesChecked == 0)
            fails.Add("no pad frame was checked");
        if (_padClipViolations > 0)
            fails.Add($"{_padClipViolations} pad plume samples longer than the distance to the deck");
        if (_centreFirstLength is not { } centreLength)
            fails.Add("the centre engine's plume was not measured on the pad");
        else if (Math.Abs(centreLength - UnityCentreOnPadMetres) > 0.1 * UnityCentreOnPadMetres)
            fails.Add($"the centre plume on the pad ran {centreLength:F2} m in its first frame, not within 10 percent of Unity's {UnityCentreOnPadMetres} m");
        if (_pressureMaxLengthRelative > 0.1)
            fails.Add($"a nozzle's own pressure changed its plume length by {_pressureMaxLengthRelative:P1}, the one-pressure shortcut no longer holds");
        if (_bloomAltitude is null)
            fails.Add("the plume never switched to the bloom regime");
        else if (_bloomPressure is > ExhaustRules.StraightPressureAtm + 1e-9 || _lastDensePressure is <= ExhaustRules.StraightPressureAtm)
            fails.Add("the regime did not switch at the straight-column pressure");
        if (_regimeInconsistent)
            fails.Add("a plume regime disagreed with the shared rule at the session's pressure");
        if (_swivelReport is null)
            fails.Add("no close-up of the swivel engine at full throttle was taken");
        if (_census is null || !_census.Finished)
            fails.Add("the plume census (plan 322) did not finish");
        if (_census is not null)
            fails.AddRange(_census.Fails.Take(40));
        if (_maxAltitude < PlumesEndAltitudeMetres && !CensusOnly)
            fails.Add($"the flight reached only {_maxAltitude:F0} m");
        Failed = fails.Count > 0;
        return new
        {
            scenario = _scenario,
            fails,
            framesChecked = _framesChecked,
            countMismatchFrames = _countMismatchFrames,
            maxPlumesDrawn = _maxPlumes,
            maxFiringNozzlesExpected = _maxExpected,
            ignitionSeconds = Round(_ignitionTime),
            maxAltitudeMetres = Round(_maxAltitude, 1),
            regime = new
            {
                straightPressureAtm = ExhaustRules.StraightPressureAtm,
                lastDenseAltitudeMetres = Round(_lastDenseAltitude ?? double.NaN, 2),
                lastDensePressureAtm = Round(_lastDensePressure ?? double.NaN, 6),
                firstBloomAltitudeMetres = Round(_bloomAltitude ?? double.NaN, 2),
                firstBloomPressureAtm = Round(_bloomPressure ?? double.NaN, 6),
            },
            pad = new
            {
                framesChecked = _padFramesChecked,
                plumeSamplesWithADeckBelow = _padPlumeSamples,
                clipViolations = _padClipViolations,
                clippedPlumeSamples = _padClippedFrames,
                minAllowedMinusLengthMetres = Round(_padMinClearance, 4),
                plumesAtFrames = _padPlumes,
            },
            ownPressure = new
            {
                samples = _pressureSamples,
                maxRelativePressureDifference = Round(_pressureMaxRelative, 6),
                regimeDiffers = _pressureRegimeDiffers,
                maxRelativeLengthDifference = Round(_pressureMaxLengthRelative, 6),
            },
            centreOnPad = new
            {
                firstLengthMetres = Round(_centreFirstLength ?? double.NaN, 3),
                unityReferenceMetres = UnityCentreOnPadMetres,
                trace = _centreTrace,
            },
            census = _census?.Report(),
            swivelCloseUp = _swivelReport,
            samples = _regimeSamples,
            shots = _shots,
        };
    }

    private object ReportSmoke()
    {
        var fails = new List<string>();
        if (_burnPeak < 50)
            fails.Add($"only {_burnPeak} puffs after a burn of {SmokePauseAt - SmokeStageAt:F0} s");
        if (_pausedFrames == 0)
            fails.Add("no paused frame was measured");
        if (_pausedGrowthFrames > 0)
            fails.Add($"the puff count changed on {_pausedGrowthFrames} paused frames");
        if (_pausedEmissionFrames > 0)
            fails.Add($"the smoke stepped or emitted on {_pausedEmissionFrames} paused frames");
        var ratio = _warp1Emitted > 0 ? (double)_warp4Emitted / _warp1Emitted : double.NaN;
        if (!(ratio > 3.6 && ratio < 4.4))
            fails.Add($"emission at warp 4 over warp 1 was {ratio:F2}, not 4 within 10 percent");
        if (_afterResumeCountEnd <= 0)
            fails.Add("no puffs after resuming");
        var cloudProbe = _cloudProbeEnd - _cloudProbeStart;
        if (_cloudProbeStart < 0 || _cloudProbeEnd < 0 || cloudProbe <= 0)
            fails.Add("the launch cloud probe (radar altitude forced to 4 m) raised no puffs");
        Failed = fails.Count > 0;
        return new
        {
            scenario = _scenario,
            fails,
            burnPuffsAtPause = _burnCount,
            burnPeak = _burnPeak,
            paused = new
            {
                frames = _pausedFrames,
                countAtStart = _pausedCountStart,
                emittedAtStart = _pausedEmittedStart,
                framesWhereCountChanged = _pausedGrowthFrames,
                framesWhereSmokeSteppedOrEmitted = _pausedEmissionFrames,
            },
            warp = new { emittedInOneSecondAtWarp1 = _warp1Emitted, emittedInOneSecondAtWarp4 = _warp4Emitted, ratio = Round(ratio, 3) },
            afterResume = new { countStart = _afterResumeCountStart, countEnd = _afterResumeCountEnd },
            cap = _smoke.Cap,
            emittedFromEngineTrails = _smoke.EngineEmittedTotal,
            emittedAsLaunchCloud = _smoke.CloudEmittedTotal,
            launchCloudProbe = new { radarForcedMetres = 4.0, puffsEmitted = _cloudProbeEnd - _cloudProbeStart },
            launchCloudTrace = _cloudTrace,
            trace = _smokeTrace.Select(s => new { t = s.T, puffs = s.Count }).ToList(),
            shots = _shots,
        };
    }

    private object ReportRcs()
    {
        var fails = new List<string>();
        if (_rcsThrusterCount <= 0)
            fails.Add("the session reported no RCS thrusters");
        if (_rcsStrayBeforeOn > 0)
            fails.Add($"{_rcsStrayBeforeOn} puffs before RCS was switched on");
        if (_rcsRightPhase is null || (int)_rcsRightPhase["count"]! == 0)
            fails.Add("no thruster puffed for translate right");
        if (_rcsUpPhase is null || (int)_rcsUpPhase["count"]! == 0)
            fails.Add("no thruster puffed for translate up");
        if (_rcsSetMismatchFrames > 0)
            fails.Add($"the puffed thrusters differed from the session's firing set on {_rcsSetMismatchFrames} frames");
        if (_rcsDirectionMismatches > 0)
            fails.Add($"{_rcsDirectionMismatches} streaks did not run against their thruster's push");
        if (_rightTranslation is null || _upTranslation is null || _rightNet is null || _upNet is null)
            fails.Add("the session fired no translation thrusters");
        else
        {
            if (_rightTranslation.SetEquals(_upTranslation))
                fails.Add("translate right and translate up fired the same thrusters");
            var dot = _rightNet[0] * _upNet[0] + _rightNet[1] * _upNet[1] + _rightNet[2] * _upNet[2];
            if (Math.Abs(dot) > 0.3)
                fails.Add($"the net pushes of right and up are not perpendicular (dot {dot:F2})");
        }
        if (_rcsMissingTranslation > 0)
            fails.Add($"{_rcsMissingTranslation} translation thruster samples had no puff");
        if (!_rcsAfterReleaseMatches)
            fails.Add($"{RcsPuffRules.PuffSeconds + 0.1:F1} s after the key was released {_rcsAfterRelease} thrusters had a puff against {_rcsFiringAfterRelease} fired");
        Failed = fails.Count > 0;
        return new
        {
            scenario = _scenario,
            fails,
            thrusters = _rcsThrusterCount,
            directionalThrusters = _rcsDirectional,
            strayPuffsBeforeRcsOn = _rcsStrayBeforeOn,
            framesWithFiringThrusters = _rcsFramesFiring,
            rcsEmissiveChannels = _rcsGlowChannels,
            rcsEmissiveMaxPosition = _rcsGlowMax,
            rcsEmissiveMostLitAtOnce = _rcsGlowLitMax,
            setMismatchFrames = _rcsSetMismatchFrames,
            streakDirectionMismatches = _rcsDirectionMismatches,
            puffsAfterRelease = _rcsAfterRelease,
            thrustersFiredAfterRelease = _rcsFiringAfterRelease,
            translationThrustersWithoutAPuff = _rcsMissingTranslation,
            netTranslationPushRight = _rightNet,
            netTranslationPushUp = _upNet,
            phases = _rcsPhases,
            shots = _shots,
        };
    }

    private static double? Round(double value, int digits = 4) =>
        double.IsFinite(value) ? Math.Round(value, digits, MidpointRounding.AwayFromZero) : null;
}
