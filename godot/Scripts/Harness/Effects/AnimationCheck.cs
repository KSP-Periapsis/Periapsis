// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Config;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using SimVec3 = Periapsis.Sim.Math.Vec3;

namespace Periapsis.GodotHead;

/// <summary>
/// The part-state measurements of the harness scenarios <c>deploy</c>, <c>chute</c>, <c>linked</c>, <c>variants</c> and <c>heat</c> (plan 265).
/// Each reads the posed nodes back (through <see cref="GodotFrames.ToModelTrs"/> into the model's own axes, or in the Godot world) and
/// compares them with numbers that do not come from the posing code: the raw end keys of the clip, the part's config lines, the
/// link position of the craft file, hand colour values. The scenario also drives the session (a gear toggle, panel deploy, light switch,
/// forced chute phases, forced temperature ratios), as the player's keys would.
/// </summary>
public sealed partial class AnimationCheck
{
    public const double PoseTolerance = 1e-5;
    public const double RotationToleranceDegrees = 0.01;
    public const double SunErrorSlackDegrees = 1.0;
    public const double LinkToleranceMetres = 0.01;
    public const double AxisToleranceDegrees = 1.0;

    private readonly string _scenario;
    private readonly VesselNodes _vessel;
    private readonly DemoFreePlaySession _session;
    private readonly Func<Vector3> _up;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private readonly Hud? _hud;
    private readonly List<string> _actions = new();
    private readonly List<string> _notes = new();

    public bool Failed { get; private set; }

    public AnimationCheck(string scenario, VesselNodes vessel, DemoFreePlaySession session, Func<Vector3> up, Action<string> saveShot, string outDir, Hud? hud = null)
    {
        _hud = hud;
        _scenario = scenario;
        _vessel = vessel;
        _session = session;
        _up = up;
        _saveShot = saveShot;
        _outDir = outDir;
    }

    // ---- driving the session ---------------------------------------------------------------------------------------------------

    private bool _retracted, _extended, _lightsOn;

    /// <summary>The chute phases the scenario forces, in order: from (seconds), phase and fraction.</summary>
    private static readonly (double From, ParachutePhase Phase, double Fraction)[] ChuteSchedule =
    {
        (0.0, ParachutePhase.Stowed, 0.0),
        (0.5, ParachutePhase.SemiDeploying, 0.5),
        (1.0, ParachutePhase.SemiDeployed, 1.0),
        (1.5, ParachutePhase.Deploying, 0.5),
        (2.0, ParachutePhase.Cut, 0.0),
        (2.6, ParachutePhase.Deployed, 1.0),
    };

    /// <summary>The temperature ratios the heat scenario forces, in order: from (seconds) and ratio.</summary>
    private static readonly (double From, double Ratio)[] HeatSchedule = { (0.0, 0.0), (0.4, 0.5), (0.8, 0.75), (1.2, 1.0) };

    /// <summary>Called before each session step, with the scenario time. Drives the actions the scenario needs.</summary>
    public void DriveBeforeStep(double t)
    {
        switch (_scenario)
        {
            case Harness.DeployScenario:
                if (!_retracted && t >= 1.0)
                {
                    _retracted = true;
                    Act(DemoFreePlaySession.ActionToggleGear, "");
                    foreach (var (id, _) in PartsWith(i => _vessel.Deploys[i] is { Spec.IsWheelDeployment: false }))
                    {
                        foreach (var action in _session.GetAvailableActions(0, id))
                        {
                            if (action.ActionId.StartsWith("Deploy", StringComparison.Ordinal) && !action.ActionId.Contains("Parachute"))
                                Act(action.ActionId, id);
                        }
                    }
                }
                if (!_lightsOn && t >= 2.0)
                {
                    _lightsOn = true;
                    foreach (var (id, _) in PartsWith(i => _vessel.Lights[i] is not null))
                        Act(DemoFreePlaySession.ActionToggleLight, id);
                }
                if (!_disturbed && t >= DisturbAtSeconds)
                {
                    _disturbed = true;
                    _vessel.UseSimFacing = false;
                    foreach (var deploy in _vessel.Deploys)
                        deploy?.DisturbTracking(1.0);
                }
                if (!_extended && t >= 8.0)
                {
                    _extended = true;
                    Act(DemoFreePlaySession.ActionToggleGear, "");
                    foreach (var (id, _) in PartsWith(i => _vessel.Lights[i] is not null))
                        Act(DemoFreePlaySession.ActionToggleLight, id);
                }
                break;
            case Harness.HeatScenario:
            {
                double? ratio = null;
                foreach (var (from, value) in HeatSchedule)
                {
                    if (t >= from - 1e-9)
                        ratio = value;
                }
                _vessel.ForcedHeatRatio = ratio;
                // Plan 448: the shields' ablator runs out as the heat climbs (full at ratio 0, spent at 1).
                double? left = null;
                for (var k = 0; k < HeatSchedule.Length; k++)
                {
                    if (t >= HeatSchedule[k].From - 1e-9)
                        left = 1.0 - HeatSchedule[k].Ratio;
                }
                _vessel.ForcedAblatorFraction = left;
                break;
            }
        }
    }

    /// <summary>
    /// Called after each session step and before the frame is captured. The chute scenario forces its phases here: a chute that is open
    /// while the vessel sits on the pad is cut by the sim's own rule at the next step, so the state is written after the step.
    /// </summary>
    public void DriveAfterStep(double t)
    {
        if (_scenario != Harness.ChuteScenario)
            return;
        if (ChuteLook)
        {
            DriveChuteLook(t);
            return;
        }
        var index = -1;
        for (var k = 0; k < ChuteSchedule.Length; k++)
        {
            if (t >= ChuteSchedule[k].From - 1e-9)
                index = k;
        }
        if (index >= 0)
        {
            var (_, phase, fraction) = ChuteSchedule[index];
            ForceChuteStates(phase, fraction);
        }
        // From the Deployed phase on, the canopies trail along a fixed airflow, so the orientation can be measured.
        _vessel.AirflowOverride = t >= 2.6 ? AirflowDirection : null;
        _vessel.AirspeedOverride = 50.0;
    }

    /// <summary>The airflow the chute scenario forces, in the Godot world (a unit vector, not along any axis).</summary>
    private static readonly Vector3 AirflowDirection = new Vector3(0.3, -0.5, 0.8).Normalized();

    private void Act(string actionId, string partId)
    {
        var error = _session.ExecuteAction(0, partId, actionId);
        _actions.Add($"{actionId} {(partId.Length == 0 ? "(vessel)" : partId)}: {error ?? "ok"}");
    }

    private IEnumerable<(string Id, int Index)> PartsWith(Func<int, bool> filter)
    {
        var parts = _session.CaptureFrame().Vessels[0].Parts;
        if (parts is null)
            yield break;
        for (var i = 0; i < parts.Count && i < _vessel.PartNodes.Count; i++)
        {
            if (parts[i].PartInstanceId is { } id && filter(i))
                yield return (id, i);
        }
    }

    private void ForceChuteStates(ParachutePhase phase, double fraction)
    {
        var entry = _session.World.Vessels[0];
        var states = entry.ParachuteStates is { } existing
            ? new Dictionary<string, ParachuteState>(existing, StringComparer.Ordinal)
            : new Dictionary<string, ParachuteState>(StringComparer.Ordinal);
        foreach (var (id, _) in PartsWith(i => _vessel.Chutes[i] is not null))
            states[id] = new ParachuteState(phase, fraction, Forced: true);
        _session.World.SetParachuteStates(0, states);
    }

    // ---- sampling ----------------------------------------------------------------------------------------------------------------

    private sealed class EndStats
    {
        public int Samples;
        public double MaxPosition, MaxRotationDegrees, MaxScale;
        public readonly Dictionary<(int, string), (Vector3 Position, Quaternion Rotation)> Poses = new();
    }

    private readonly EndStats _retractedStats = new(), _extendedStats = new();
    private int _lightSamplesOn, _lightSamplesOff, _lightMismatch;
    private readonly Dictionary<int, double> _fullSince = new();
    private double _sunErrorFinal = double.NaN, _sunErrorMax = double.NaN, _sunFloorFinal = double.NaN, _simFacingGapFinal = double.NaN;
    private int _sunSamples, _panelCount, _gearCount, _otherDeployCount;
    private bool _closeShot;

    // Chute.
    private readonly HashSet<ParachutePhase> _chutePhasesSeen = new();
    private int _chuteSamples, _chuteVisibilityMismatch;
    private double _chuteMaxScaleError, _chuteMaxEndKeyError, _chuteAxisErrorFinal = double.NaN;
    private int _chuteEndKeySamples;

    // Heat.
    private bool _coolShotTaken, _retractedShotTaken;

    /// <summary>One frame after the nodes were posed from <paramref name="frame"/>.</summary>
    public void Sample(RenderFrameSnapshot frame, double t, OrbitCamera camera)
    {
        if (frame.Vessels.Count == 0 || frame.Vessels[0].Parts is not { } parts)
            return;
        var vessel = frame.Vessels[0];
        switch (_scenario)
        {
            case Harness.DeployScenario:
                SampleDeploy(parts, vessel, t);
                PlaceShotCamera(camera);
                if (!_retractedShotTaken && t >= 7.0)
                {
                    // The gear is up (retracted at 1 s, down again at 8 s): the mid-run picture, with the final one showing it down.
                    _retractedShotTaken = true;
                    _saveShot(System.IO.Path.Combine(_outDir, "harness-deploy-retracted.png"));
                }
                break;
            case Harness.ChuteScenario:
                if (ChuteLook)
                    SampleChuteLook(parts, t, camera);
                else
                    SampleChute(parts);
                break;
            case Harness.HeatScenario: SampleHeat(t, camera); break;
        }
    }

    private void SampleDeploy(IReadOnlyList<RenderPartSnapshot> parts, RenderVesselSnapshot vessel, double t)
    {
        _gearCount = 0;
        _panelCount = 0;
        _otherDeployCount = 0;
        for (var i = 0; i < parts.Count && i < _vessel.Deploys.Count; i++)
        {
            if (_vessel.Deploys[i] is { } deploy)
            {
                var fraction = parts[i].DeployFraction ?? deploy.DefaultFraction;
                if (deploy.Spec.IsWheelDeployment)
                    _gearCount++;
                if (deploy.TracksSun)
                    _panelCount++;
                else if (!deploy.Spec.IsWheelDeployment)
                    _otherDeployCount++;   // plan 1542: an antenna, a radiator or a boom that does not track the sun
                var end = fraction < 1e-9 ? 0 : fraction > 1.0 - 1e-9 ? 1 : -1;
                if (end >= 0)
                    CompareEnd(i, deploy, end);
                if (deploy.TracksSun && end == 1)
                    SampleSun(i, deploy, vessel, t);
                else
                    _fullSince.Remove(i);
            }
            if (i < _vessel.Lights.Count && _vessel.Lights[i] is { } lights && parts[i].PartInstanceId is { } id)
            {
                var expected = _session.IsLightOn(0, id);
                // Plan 373: a light fades (about 0.4 s), so the nodes are compared once it has settled.
                if (lights.IsOn != expected || (lights.Settled && lights.Lights.Any(l => l.Visible != expected)))
                    _lightMismatch++;
                if (expected) _lightSamplesOn++; else _lightSamplesOff++;
            }
        }
    }

    /// <summary>
    /// A part at a settled end of its clip: every target node read back into the model's axes against the pose the clip's own end keys
    /// give (raw key values, no evaluator): the first key at clip time 0, the last at the clip's end.
    /// </summary>
    private void CompareEnd(int index, DeployNodes deploy, int end)
    {
        var stats = end == 0 ? _retractedStats : _extendedStats;
        var atClipEnd = end == 1 == (deploy.Spec.DeployedPosition >= 0.5);
        var clip = deploy.Clip;
        foreach (var target in deploy.Targets)
        {
            if (target.Node == deploy.Pivot)
                continue;
            var (position, rotation, scale) = GodotFrames.ToModelTrs(target.Node.Transform);
            var expected = EndPose(clip, target.Path, atClipEnd, target.Rest);
            stats.MaxPosition = Math.Max(stats.MaxPosition, (position - new Vector3(expected.Position.X, expected.Position.Y, expected.Position.Z)).Length());
            stats.MaxScale = Math.Max(stats.MaxScale, (scale - new Vector3(expected.Scale.X, expected.Scale.Y, expected.Scale.Z)).Length());
            var q = new Quaternion(expected.Rotation.X, expected.Rotation.Y, expected.Rotation.Z, expected.Rotation.W);
            // The angle of the relative rotation from its vector part: acos of a dot near 1 turns a 1e-8 rounding into 0.02 degrees.
            var relative = rotation.Normalized() * q.Normalized().Inverse();
            var rotationError = 2.0 * Math.Atan2(new Vector3(relative.X, relative.Y, relative.Z).Length(), Math.Abs(relative.W)) * 180.0 / Math.PI;
            stats.MaxRotationDegrees = Math.Max(stats.MaxRotationDegrees, rotationError);
            stats.Poses[(index, target.Path)] = (position, rotation);
            stats.Samples++;
        }
    }

    private static ClipTransformPose EndPose(Periapsis.Data.Model.AnimationClip clip, string path, bool atClipEnd, ClipTransformPose rest)
    {
        var duration = clip.Duration;
        var time = atClipEnd ? duration : 0.0;
        double? px = null, py = null, pz = null, rx = null, ry = null, rz = null, rw = null, sx = null, sy = null, sz = null;
        double? ex = null, ey = null, ez = null;
        foreach (var curve in clip.Curves)
        {
            if (curve.Kind != AnimationCurveKind.Transform || curve.Keys.Count == 0 || curve.TargetPath != path)
                continue;
            var value = RawKeyValue(curve, time);
            switch (curve.Property)
            {
                case ClipPose.LocalPositionX: px = value; break;
                case ClipPose.LocalPositionY: py = value; break;
                case ClipPose.LocalPositionZ: pz = value; break;
                case ClipPose.LocalRotationX: rx = value; break;
                case ClipPose.LocalRotationY: ry = value; break;
                case ClipPose.LocalRotationZ: rz = value; break;
                case ClipPose.LocalRotationW: rw = value; break;
                case ClipPose.LocalEulerX: ex = value; break;
                case ClipPose.LocalEulerY: ey = value; break;
                case ClipPose.LocalEulerZ: ez = value; break;
                case ClipPose.LocalScaleX: sx = value; break;
                case ClipPose.LocalScaleY: sy = value; break;
                case ClipPose.LocalScaleZ: sz = value; break;
            }
        }
        var q = new Quaternion(rx ?? rest.Rotation.X, ry ?? rest.Rotation.Y, rz ?? rest.Rotation.Z, rw ?? rest.Rotation.W).Normalized();
        if (rx is null && ry is null && rz is null && rw is null && (ex is not null || ey is not null || ez is not null))
        {
            // Plan 1542: Euler channels (degrees); an axis the clip does not drive keeps the rest angle.
            var (restX, restY, restZ) = ClipPose.ToEulerDegrees(rest.Rotation);
            var e = ClipPose.FromEulerDegrees(ex ?? restX, ey ?? restY, ez ?? restZ);
            q = new Quaternion((float)e.X, (float)e.Y, (float)e.Z, (float)e.W);
        }
        return new ClipTransformPose(
            new SimVec3(px ?? rest.Position.X, py ?? rest.Position.Y, pz ?? rest.Position.Z),
            new Periapsis.Sim.Math.Quat(q.X, q.Y, q.Z, q.W),
            new SimVec3(sx ?? rest.Scale.X, sy ?? rest.Scale.Y, sz ?? rest.Scale.Z));
    }

    /// <summary>The value of a curve at a time that is at or beyond one of its ends: the first or the last key's value as stored.</summary>
    private static double RawKeyValue(AnimationCurve curve, double time)
    {
        var first = curve.Keys[0];
        var last = curve.Keys[^1];
        return time <= first.Time ? first.Value : time >= last.Time ? last.Value : double.NaN;
    }

    /// <summary>When the harness turns each panel away from the sun and stops using the session's facing (seconds).</summary>
    public const double DisturbAtSeconds = 9.0;

    /// <summary>From when the panels, seeking the sun at the tracking rate alone, are measured (the 1 rad turn takes 2 s at 0.5 rad/s).</summary>
    public const double SeekMeasuredFromSeconds = 12.0;

    private void SampleSun(int index, DeployNodes deploy, RenderVesselSnapshot vessel, double t)
    {
        if (!_fullSince.TryGetValue(index, out var since))
        {
            _fullSince[index] = t;
            return;
        }
        if (vessel.CameraLocalSunDirection is not { } sunSim || deploy.FacingWorld() is not { } facing || deploy.PivotAxisWorld() is not { } axis)
            return;
        var sun = GodotFrames.Direction(sunSim);
        var error = SunTracking.ErrorDegrees(ToSim(facing), ToSim(sun));
        var floor = SunTracking.FloorDegrees(ToSim(axis), ToSim(sun));
        _lastVectors = new { sun = V(sun), facing = V(facing), pivotAxis = V(axis), trackAngleDegrees = Math.Round(deploy.TrackAngleRadians * 180.0 / Math.PI, 3), t = Math.Round(t, 3) };
        if (t < DisturbAtSeconds)
        {
            // Phase A: a panel that has been fully out for a second faces the session's facing, which is the sun.
            if (t - since < 1.0)
                return;
            _sunErrorFinal = error;
            _sunErrorMax = double.IsNaN(_sunErrorMax) ? error : Math.Max(_sunErrorMax, error);
            _sunFloorFinal = floor;
            _simFacingGapFinal = deploy.SimFacingWorld is { } simFacing ? SunTracking.ErrorDegrees(ToSim(facing), ToSim(simFacing)) : double.NaN;
            _sunSamples++;
        }
        else if (t < SeekMeasuredFromSeconds)
        {
            // Phase B, start: the turned-away panel's error, before the tracking has undone it.
            // (The turn lands in the step after DisturbAtSeconds, so the first frame or two still read the old pose.)
            if (t >= DisturbAtSeconds + 0.05 && double.IsNaN(_seekErrorAfterDisturb))
                _seekErrorAfterDisturb = error;
        }
        else
        {
            _seekErrorFinal = error;
            _seekErrorMax = double.IsNaN(_seekErrorMax) ? error : Math.Max(_seekErrorMax, error);
            _seekFloorFinal = floor;
            _seekSamples++;
        }
    }

    private object? _lastVectors;

    private static double[] V(Vector3 v) => new[] { Math.Round(v.X, 4), Math.Round(v.Y, 4), Math.Round(v.Z, 4) };

    private double _seekErrorAfterDisturb = double.NaN, _seekErrorFinal = double.NaN, _seekErrorMax = double.NaN, _seekFloorFinal = double.NaN;
    private int _seekSamples;
    private bool _disturbed;

    private static SimVec3 ToSim(Vector3 v) => new(v.X, v.Y, v.Z);

    private void SampleChute(IReadOnlyList<RenderPartSnapshot> parts)
    {
        for (var i = 0; i < parts.Count && i < _vessel.Chutes.Count; i++)
        {
            if (_vessel.Chutes[i] is not { } chute)
                continue;
            var state = parts[i].Parachute ?? default;
            var pose = ChuteCanopyPose.From(state);
            _chutePhasesSeen.Add(state.Phase);
            _chuteSamples++;
            if ((chute.Cap is not null && chute.Cap.Visible != pose.CapVisible) || chute.Canopy.Visible != pose.CanopyVisible)
                _chuteVisibilityMismatch++;
            if (!pose.CanopyVisible)
                continue;
            var clip = pose.Clip == ChuteCanopyClip.Semi ? chute.SemiClip : chute.FullClip;
            if (clip is null)
                continue;
            var rest = chute.CanopyRestScale;
            var expected = ChuteCanopyPose.SampleScale(clip, chute.CanopyName, pose.ClipFraction, (rest.X, rest.Y, rest.Z));
            var now = chute.CanopyScaleNow;
            _chuteMaxScaleError = Math.Max(_chuteMaxScaleError, (now - new Vector3(expected.X, expected.Y, expected.Z)).Length());
            if (pose.ClipFraction >= 1.0 - 1e-9)
            {
                // At the end of a clip: the last keys' values as stored.
                var end = new[] { rest.X, rest.Y, rest.Z };
                foreach (var curve in clip.Curves)
                {
                    if (curve.Kind != AnimationCurveKind.Transform || curve.Keys.Count == 0 || !ClipPose.TargetMatches(curve.TargetPath, chute.CanopyName))
                        continue;
                    var channel = curve.Property == ClipPose.LocalScaleX ? 0 : curve.Property == ClipPose.LocalScaleY ? 1 : curve.Property == ClipPose.LocalScaleZ ? 2 : -1;
                    if (channel >= 0)
                        end[channel] = curve.Keys[^1].Value;
                }
                _chuteMaxEndKeyError = Math.Max(_chuteMaxEndKeyError, (now - new Vector3(end[0], end[1], end[2])).Length());
                _chuteEndKeySamples++;
            }
            if (_vessel.AirflowOverride is { } flow)
            {
                var axis = (chute.Canopy.GlobalTransform.Basis.Orthonormalized() * GodotFrames.ModelTranslationDelta(new Vector3(0, 0, 1))).Normalized();
                _chuteAxisErrorFinal = Math.Acos(Math.Clamp(axis.Dot(flow.Normalized()), -1.0, 1.0)) * 180.0 / Math.PI;
            }
        }
    }

    private void SampleHeat(double t, OrbitCamera camera)
    {
        PlaceShotCamera(camera);
        var ratio = _vessel.ForcedHeatRatio ?? 0.0;
        if (!_coolShotTaken && ratio <= 0.0 && t >= 0.3)
        {
            _coolShotTaken = true;
            _coolEmission = ReadEmission();
            _saveShot(System.IO.Path.Combine(_outDir, "harness-heat-cool.png"));
        }
        // Plan 268: the amber indicator (a ratio between the thresholds), the red one is the final shot.
        if (!_warningShotTaken && Math.Abs(ratio - 0.75) < 1e-9 && t >= 1.1)
        {
            _warningShotTaken = true;
            _saveShot(System.IO.Path.Combine(_outDir, "harness-heat-warning.png"));
        }
        // The last frame of each ratio is the one that stays in the table.
        _heatByRatio[ratio] = Read(ratio);
        _charByRatio[ratio] = ReadChar();
        // Plan 268: the overheat indicator as the HUD drew it in the frame before (it is refreshed after this sample, so each ratio's last frame is its own).
        if (_hud?.Heat is { } indicator)
            _indicatorByRatio[ratio] = (indicator.Level, indicator.Text, indicator.BarFraction, indicator.Tint);
    }

    private readonly Dictionary<double, (int Shields, double Fraction, double Expected, double Multiplier, double MaxError)> _charByRatio = new();

    /// <summary>
    /// Plan 448: every ablative shield's char at the forced ablator fraction (1 minus the forced heat ratio), against the stock curves worked out by hand: the burn colour
    /// runs 0 to 1 over the position (a smoothstep: two keys, no tangents) with alpha 0.8, so a surface is multiplied by <c>1 - 0.8 (1 - burn)</c>. The drawn albedo must be the original times that.
    /// </summary>
    private (int Shields, double Fraction, double Expected, double Multiplier, double MaxError) ReadChar()
    {
        var fraction = _vessel.ForcedAblatorFraction ?? 1.0;
        // The curves have two keys and no tangents: a key without tangents is flat, so the curve between them is the smoothstep.
        var burn = fraction * fraction * (3.0 - 2.0 * fraction);
        var expected = 1.0 - 0.8 * (1.0 - burn);
        var shields = 0;
        double maxError = 0, multiplier = 0;
        foreach (var heat in _vessel.HeatTints)
        {
            if (heat?.Char is not { FirstAlbedo: { } albedo, FirstOriginal: { } original } shield)
                continue;
            shields++;
            multiplier = shield.AppliedMultiplier.R;
            maxError = Math.Max(maxError, Math.Abs(shield.AppliedMultiplier.R - expected));
            maxError = Math.Max(maxError, Math.Abs(albedo.R - original.R * expected));
            maxError = Math.Max(maxError, Math.Abs(albedo.G - original.G * expected));
            maxError = Math.Max(maxError, Math.Abs(albedo.B - original.B * expected));
        }
        return (shields, fraction, expected, multiplier, maxError);
    }

    private (int Emissive, int Glowing, int Additive)? _coolEmission;
    private bool _warningShotTaken;
    private readonly Dictionary<double, (HeatWarningLevel Level, string? Text, double Bar, Color Tint)> _indicatorByRatio = new();

    /// <summary>The first part with a temperature limit, as the forced readout of the HUD picks it: its title and limit (kelvin).</summary>
    private (string Title, double Limit)? ForcedPart()
    {
        var parts = _session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts;
        if (parts is null)
            return null;
        foreach (var part in parts)
        {
            if (_session.GetPartInfo(DemoFreePlaySession.PrimaryVesselIndex, part.PartInstanceId) is { TemperatureLimitKelvin: { } limit } info)
                return (info.DisplayName, limit);
        }
        return null;
    }

    /// <summary>
    /// The indicator the HUD must show at a forced ratio, written out by hand: hidden below 0.7, amber (the warning colour) from 0.7, red (the danger colour)
    /// from 0.8; the line "Heat N %  title K K" with N the ratio in percent and K the ratio of the limit; the bar is the ratio.
    /// </summary>
    private (bool Within, object Row) IndicatorRow(double ratio)
    {
        var expectedLevel = ratio < 0.7 ? HeatWarningLevel.Hidden : ratio < 0.8 ? HeatWarningLevel.Warning : HeatWarningLevel.Danger;
        if (!_indicatorByRatio.TryGetValue(ratio, out var shown) || ForcedPart() is not { } part)
            return (false, new { ratio, within = false, note = "no indicator sample" });
        string? expectedText = null;
        if (expectedLevel != HeatWarningLevel.Hidden)
            expectedText = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Heat {ratio * 100:F0} %  {part.Title} {ratio * part.Limit:F0} K / {part.Limit:F0} K");
        var expectedTint = expectedLevel == HeatWarningLevel.Danger ? UiTheme.Danger : UiTheme.Warning;
        var barOk = expectedLevel == HeatWarningLevel.Hidden || Math.Abs(shown.Bar - ratio) < 0.01;
        var tintOk = expectedLevel == HeatWarningLevel.Hidden || (Math.Abs(shown.Tint.R - expectedTint.R) < 1e-3 && Math.Abs(shown.Tint.G - expectedTint.G) < 1e-3 && Math.Abs(shown.Tint.B - expectedTint.B) < 1e-3);
        var within = shown.Level == expectedLevel && shown.Text == expectedText && barOk && tintOk;
        return (within, new
        {
            ratio,
            expectedLevel = expectedLevel.ToString(),
            shownLevel = shown.Level.ToString(),
            expectedText,
            shownText = shown.Text,
            barFraction = Math.Round(shown.Bar, 4),
            tintIsDanger = Math.Abs(shown.Tint.G - UiTheme.Danger.G) < 1e-3,
            within,
        });
    }

    private readonly Dictionary<double, (int Parts, int Tinted, int Overlaid, double MaxColorError, HeatTintColor Expected)> _heatByRatio = new();

    private (int Parts, int Tinted, int Overlaid, double MaxColorError, HeatTintColor Expected) Read(double ratio)
    {
        var expected = HandTint(ratio);
        var partsCount = 0;
        var tinted = 0;
        var overlaid = 0;
        var maxError = 0.0;
        for (var i = 0; i < _vessel.HeatTints.Count; i++)
        {
            if (_vessel.HeatTints[i] is not { } heat)
                continue;
            partsCount++;
            var applied = heat.Applied;
            maxError = Math.Max(maxError, Math.Max(Math.Max(Math.Abs(applied.R - expected.R), Math.Abs(applied.G - expected.G)),
                Math.Max(Math.Abs(applied.B - expected.B), Math.Abs(applied.A - expected.A))));
            if (applied.A > 0f)
                tinted++;
            // The overlay is on every mesh of the part exactly when the tint is on, and on none otherwise.
            var onCount = heat.Meshes.Count(m => m.MaterialOverlay is not null);
            if (expected.A > 0f ? onCount == heat.Meshes.Count && onCount > 0 : onCount == 0)
                overlaid++;
            if (heat.Overlay is { } overlay && expected.A > 0f)
            {
                var c = overlay.AlbedoColor;
                maxError = Math.Max(maxError, Math.Max(Math.Max(Math.Abs(c.R - expected.R), Math.Abs(c.G - expected.G)),
                    Math.Max(Math.Abs(c.B - expected.B), Math.Abs(c.A - expected.A))));
            }
        }
        return (partsCount, tinted, overlaid, maxError, expected);
    }

    /// <summary>The tint at a ratio from the hand-written ramp (dull red (0.55, 0.08, 0.02) to orange (1.0, 0.45, 0.10), nothing below 0.5, alpha 0.8 at 1).</summary>
    private static HeatTintColor HandTint(double ratio)
    {
        if (ratio <= 0.5)
            return new HeatTintColor(0, 0, 0, 0);
        var t = (float)Math.Min(1.0, (ratio - 0.5) / 0.5);
        return new HeatTintColor(0.55f + 0.45f * t, 0.08f + 0.37f * t, 0.02f + 0.08f * t, 0.8f * t);
    }

    // ---- end of run ----------------------------------------------------------------------------------------------------------------

    /// <summary>The scenario's JSON object. Call after the last frame was posed.</summary>
    public object Report(RenderFrameSnapshot frame)
    {
        var parts = frame.Vessels[0].Parts!;
        switch (_scenario)
        {
            case Harness.DeployScenario: return ReportDeploy();
            case Harness.ChuteScenario: return ReportChute();
            case Harness.LinkedScenario: return ReportLinked(parts);
            case Harness.VariantsScenario: return ReportVariants(parts);
            default: return ReportHeat();
        }
    }

    private object ReportDeploy()
    {
        (double Position, double RotationDegrees) Movement()
        {
            var position = 0.0;
            var rotation = 0.0;
            foreach (var (key, retracted) in _retractedStats.Poses)
            {
                if (!_extendedStats.Poses.TryGetValue(key, out var extended))
                    continue;
                position = Math.Max(position, (retracted.Position - extended.Position).Length());
                rotation = Math.Max(rotation, 2.0 * Math.Acos(Math.Clamp(Math.Abs(retracted.Rotation.Dot(extended.Rotation)), 0.0, 1.0)) * 180.0 / Math.PI);
            }
            return (position, rotation);
        }
        var moved = Movement();
        var bothEnds = _retractedStats.Samples > 0 && _extendedStats.Samples > 0;
        var endsOk = (_gearCount > 0 || _panelCount > 0 || _otherDeployCount > 0)
            && _extendedStats.Samples > 0 && (_gearCount == 0 || _retractedStats.Samples > 0)
            && Math.Max(_retractedStats.MaxPosition, _extendedStats.MaxPosition) < PoseTolerance
            && Math.Max(_retractedStats.MaxScale, _extendedStats.MaxScale) < PoseTolerance
            && Math.Max(_retractedStats.MaxRotationDegrees, _extendedStats.MaxRotationDegrees) < RotationToleranceDegrees
            && (!bothEnds || moved.Position > 0.01 || moved.RotationDegrees > 5.0);
        var sunOk = _panelCount == 0
            || (_sunSamples > 0 && _sunErrorMax <= _sunFloorFinal + SunErrorSlackDegrees
                && _seekSamples > 0 && _seekErrorAfterDisturb > 10.0 && _seekErrorMax <= _seekFloorFinal + SunErrorSlackDegrees);
        var lightsOk = _lightMismatch == 0 && (_vessel.Lights.All(l => l is null) || (_lightSamplesOn > 0 && _lightSamplesOff > 0));
        Failed |= !endsOk || !sunOk || !lightsOk;
        return new
        {
            gearParts = _gearCount,
            panelParts = _panelCount,
            otherDeployParts = _otherDeployCount,
            retractedEnd = new { samples = _retractedStats.Samples, maxPositionError = _retractedStats.MaxPosition, maxRotationErrorDegrees = _retractedStats.MaxRotationDegrees, maxScaleError = _retractedStats.MaxScale },
            extendedEnd = new { samples = _extendedStats.Samples, maxPositionError = _extendedStats.MaxPosition, maxRotationErrorDegrees = _extendedStats.MaxRotationDegrees, maxScaleError = _extendedStats.MaxScale },
            extendedPosesOfFirstPart = _extendedStats.Poses.Where(kv => kv.Key.Item1 == _extendedStats.Poses.Keys.Select(k => k.Item1).DefaultIfEmpty(-1).Min())
                .Select(kv => new
                {
                    path = kv.Key.Item2,
                    position = new[] { Math.Round(kv.Value.Position.X, 3), Math.Round(kv.Value.Position.Y, 3), Math.Round(kv.Value.Position.Z, 3) },
                    rotationDegrees = Math.Round(2.0 * Math.Acos(Math.Clamp(Math.Abs(kv.Value.Rotation.W), 0.0, 1.0)) * 180.0 / Math.PI, 2),
                    rotationQuaternionXyz = new[] { Math.Round(kv.Value.Rotation.X * Math.Sign(kv.Value.Rotation.W), 3), Math.Round(kv.Value.Rotation.Y * Math.Sign(kv.Value.Rotation.W), 3), Math.Round(kv.Value.Rotation.Z * Math.Sign(kv.Value.Rotation.W), 3) },
                }).ToList(),
            maxMovementBetweenEndsModelUnits = Math.Round(moved.Position, 4),
            maxRotationBetweenEndsDegrees = Math.Round(moved.RotationDegrees, 3),
            toleranceModelUnits = PoseTolerance,
            toleranceDegrees = RotationToleranceDegrees,
            endsWithin = endsOk,
            deployTargets = _vessel.Deploys.Where(d => d is not null).Select(d => new { clip = d!.ClipName, targets = d.Targets.Select(x => x.Path).ToArray(), pivot = d.Pivot?.Name.ToString() }).ToList(),
            sun = new
            {
                samples = _sunSamples,
                errorFinalDegrees = Finite(_sunErrorFinal),
                errorMaxDegrees = Finite(_sunErrorMax),
                floorDegrees = Finite(_sunFloorFinal),
                slackDegrees = SunErrorSlackDegrees,
                gapToSimFacingDegrees = Finite(_simFacingGapFinal),
                lastVectorsGodotWorld = _lastVectors,
                seekSamples = _seekSamples,
                seekErrorAfterDisturbDegrees = Finite(_seekErrorAfterDisturb),
                seekErrorFinalDegrees = Finite(_seekErrorFinal),
                seekErrorMaxDegrees = Finite(_seekErrorMax),
                seekFloorDegrees = Finite(_seekFloorFinal),
                within = sunOk,
            },
            lights = new { samplesOn = _lightSamplesOn, samplesOff = _lightSamplesOff, mismatches = _lightMismatch, within = lightsOk },
            actions = _actions,
        };
    }

    private static double? Finite(double v) => double.IsFinite(v) ? Math.Round(v, 5) : null;

    private object ReportChute()
    {
        if (ChuteLook)
            return ReportChuteLook();
        var phasesOk = _chutePhasesSeen.Contains(ParachutePhase.Stowed) && _chutePhasesSeen.Contains(ParachutePhase.SemiDeploying)
            && _chutePhasesSeen.Contains(ParachutePhase.Deploying) && _chutePhasesSeen.Contains(ParachutePhase.Deployed) && _chutePhasesSeen.Contains(ParachutePhase.Cut);
        var within = phasesOk && _chuteVisibilityMismatch == 0 && _chuteMaxScaleError < PoseTolerance && _chuteMaxEndKeyError < PoseTolerance
            && _chuteEndKeySamples > 0 && _chuteAxisErrorFinal < AxisToleranceDegrees;
        // Plan 766: every chute whose model has shroud lines draws them as ribbons (unless PERIAPSIS_CHUTE_CORDS=off took them out for a before picture).
        var cordsOff = string.Equals(System.Environment.GetEnvironmentVariable("PERIAPSIS_CHUTE_CORDS"), "off", StringComparison.OrdinalIgnoreCase);
        var cordsOk = cordsOff || _vessel.Chutes.Where(c => c is not null).All(c => c!.CordRibbons > 0);
        within &= cordsOk;
        Failed |= !within;
        return new
        {
            chutes = _vessel.Chutes.Count(c => c is not null),
            cordRibbons = _vessel.Chutes.Where(c => c is not null).Select(c => c!.CordRibbons).ToArray(),
            samples = _chuteSamples,
            phasesSeen = _chutePhasesSeen.Select(p => p.ToString()).OrderBy(x => x).ToArray(),
            visibilityMismatches = _chuteVisibilityMismatch,
            maxScaleErrorVsChuteCanopyPose = _chuteMaxScaleError,
            maxScaleErrorVsEndKeys = _chuteMaxEndKeyError,
            endKeySamples = _chuteEndKeySamples,
            canopyAxisToAirflowDegrees = Finite(_chuteAxisErrorFinal),
            axisToleranceDegrees = AxisToleranceDegrees,
            forcedStates = "phases forced on the pad (stowed, semi, semi deployed, deploying, cut, deployed), not a real descent",
            within,
        };
    }

    private object ReportHeat()
    {
        var rows = _heatByRatio.OrderBy(kv => kv.Key).Select(kv => new
        {
            ratio = kv.Key,
            parts = kv.Value.Parts,
            tintedParts = kv.Value.Tinted,
            partsWithExpectedOverlay = kv.Value.Overlaid,
            expectedRgba = new[] { Math.Round(kv.Value.Expected.R, 4), Math.Round(kv.Value.Expected.G, 4), Math.Round(kv.Value.Expected.B, 4), Math.Round(kv.Value.Expected.A, 4) },
            maxColorError = Math.Round(kv.Value.MaxColorError, 6),
        }).ToList();
        var tintWithin = rows.Count == HeatSchedule.Length && _heatByRatio.Values.All(v => v.Parts > 0 && v.Overlaid == v.Parts && v.MaxColorError < 1e-4)
            && _heatByRatio.Where(kv => kv.Key > 0.5).All(kv => kv.Value.Tinted == kv.Value.Parts)
            && _heatByRatio.Where(kv => kv.Key <= 0.5).All(kv => kv.Value.Tinted == 0);
        // Plan 268: the overheat indicator at each forced ratio.
        var indicatorRows = _hud?.Heat is null ? new List<(bool Within, object Row)>() : _heatByRatio.Keys.OrderBy(k => k).Select(IndicatorRow).ToList();
        var indicator = indicatorRows.Select(r => r.Row).ToList();
        var indicatorWithin = _hud?.Heat is null || (indicatorRows.Count == HeatSchedule.Length && indicatorRows.All(r => r.Within));
        // Plan 284: at rest no part's own emission may glow. Every emission-enabled part material must multiply its (black) colour by the mask.
        // Plan 295: the cool reading is the one at ratio 0; at the end of the run (ratio 1) the parts with a heat animation glow, the others do not.
        var (emissiveMaterials, glowing, additiveSurfaces) = _coolEmission ?? ReadEmission();
        var (_, glowingHot, _) = ReadEmission();
        var emissionWithin = emissiveMaterials > 0 && glowing == 0;
        // Plan 448: the shields' char follows the ablator left (a craft with no shield has nothing to check).
        var charRows = _charByRatio.OrderBy(kv => kv.Key).Select(kv => new
        {
            ratio = kv.Key,
            shields = kv.Value.Shields,
            ablatorFraction = Math.Round(kv.Value.Fraction, 4),
            expectedMultiplier = Math.Round(kv.Value.Expected, 4),
            multiplier = Math.Round(kv.Value.Multiplier, 4),
            maxError = Math.Round(kv.Value.MaxError, 6),
        }).ToList();
        var charWithin = _charByRatio.Values.All(v => v.Shields == 0 || v.MaxError < 1e-4);
        var within = tintWithin && indicatorWithin && emissionWithin && charWithin;
        Failed |= !within;
        return new { rows, indicator, charRows, charWithin, tintWithin, indicatorWithin, emissiveMaterials, glowingEmissiveMaterials = glowing, glowingEmissiveMaterialsAtRatio1 = glowingHot, additiveSurfaces, emissionWithin, within };
    }

    /// <summary>Plan 284: counts the vessel's emission-enabled materials, those whose effective emission is not black, and the additive surfaces.</summary>
    private (int Emissive, int Glowing, int Additive) ReadEmission()
    {
        var seen = new HashSet<Material>();
        int emissive = 0, glowing = 0, additive = 0;
        var stack = new Stack<Node>();
        stack.Push(_vessel.Root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            foreach (var child in node.GetChildren())
                stack.Push(child);
            if (node is not MeshInstance3D { Mesh: { } mesh })
                continue;
            for (var s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                // Plan 295: a part with a glow animation draws its own copy of the material (a surface override).
                var drawn = ((MeshInstance3D)node).GetSurfaceOverrideMaterial(s) ?? mesh.SurfaceGetMaterial(s);
                if (drawn is not BaseMaterial3D m || !seen.Add(m))
                    continue;
                if (m.BlendMode == BaseMaterial3D.BlendModeEnum.Add)
                    additive++;
                if (!m.EmissionEnabled)
                    continue;
                emissive++;
                var black = m.Emission.R < 1e-6f && m.Emission.G < 1e-6f && m.Emission.B < 1e-6f;
                var effectivelyBlack = m.EmissionOperator == BaseMaterial3D.EmissionOperatorEnum.Multiply && black;
                if (!effectivelyBlack)
                    glowing++;
            }
        }
        return (emissive, glowing, additive);
    }

    private object ReportLinked(IReadOnlyList<RenderPartSnapshot> parts)
    {
        var rows = new List<object>();
        var allWithin = true;
        for (var i = 0; i < parts.Count && i < _vessel.LinkedMeshes.Count; i++)
        {
            if (_vessel.LinkedMeshes[i] is not { } linked || parts[i].LinkedMesh is not { } link)
                continue;
            var farEnd = linked.FarEndWorld();
            var target = linked.TargetAnchor.GlobalPosition;
            var expectedEnd = linked.LinkEndWorld(link);
            var start = linked.Clone.GlobalTransform.Origin;
            var lineOrigin = linked.Line.GlobalPosition;
            var toTarget = (farEnd - target).Length();
            var toLink = (farEnd - expectedEnd).Length();
            var startGap = (lineOrigin - start).Length();
            var length = (farEnd - lineOrigin).Length();
            var expectedLength = (expectedEnd - start).Length();
            // By hand: the link position's length in metres (plan 336: the position is in the part's own frame, not under the scaled model root).
            var handLength = Math.Sqrt(link.Position.X * link.Position.X + link.Position.Y * link.Position.Y + link.Position.Z * link.Position.Z);
            var within = toTarget < LinkToleranceMetres && toLink < LinkToleranceMetres && startGap < LinkToleranceMetres
                && Math.Abs(length - expectedLength) < LinkToleranceMetres && Math.Abs(length - handLength) < LinkToleranceMetres;
            allWithin &= within;
            rows.Add(new
            {
                part = parts[i].PartName,
                index = i,
                linkPositionMetres = new[] { Math.Round(link.Position.X, 4), Math.Round(link.Position.Y, 4), Math.Round(link.Position.Z, 4) },
                farEndToTargetAnchorMetres = Math.Round(toTarget, 5),
                farEndToLinkPositionMetres = Math.Round(toLink, 5),
                lineOriginToPartOriginMetres = Math.Round(startGap, 5),
                lineLengthMetres = Math.Round(length, 5),
                expectedLengthMetres = Math.Round(expectedLength, 5),
                handLengthMetres = Math.Round(handLength, 5),
                within,
            });
        }
        allWithin &= rows.Count > 0;
        Failed |= !allWithin;
        return new { linkedParts = rows.Count, toleranceMetres = LinkToleranceMetres, parts = rows, within = allWithin };
    }

    private object ReportVariants(IReadOnlyList<RenderPartSnapshot> parts)
    {
        var rows = new List<object>();
        var allWithin = true;
        var checkedObjects = 0;
        for (var i = 0; i < parts.Count && i < _vessel.PartNodes.Count; i++)
        {
            if (_vessel.PartDefinitionAt(i) is not { } def || CraftVariantNode(def) is not { } module || _vessel.CloneAt(i) is not { } clone)
                continue;
            var shrouds = PartVisibility.ShroudNames(def);
            // The expected objects come straight from the part's config lines: the VARIANT whose name the part flies (or baseVariant, or the first).
            var variants = module.Nodes.Where(n => n.Name == "VARIANT").ToList();
            var wanted = parts[i].VariantName ?? module.GetValues("baseVariant").FirstOrDefault()?.Trim();
            var variant = variants.FirstOrDefault(v => v.GetValues("name").FirstOrDefault()?.Trim() == wanted) ?? variants[0];
            var objects = new List<object>();
            var partWithin = true;
            foreach (var go in variant.Nodes.Where(n => n.Name == "GAMEOBJECTS"))
            {
                foreach (var pair in go.Pairs)
                {
                    var name = pair.Key.Trim();
                    var wantShown = string.Equals(pair.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase);
                    // A shown shroud follows the shroud rule (shown only with something stack-mounted underneath).
                    var expected = wantShown && shrouds.Contains(name) ? parts[i].HasStackChildBelow : wantShown;
                    var node = GodotClipTree.Find(clone, name);
                    var actual = node?.Visible;
                    var visibleMeshes = node is null ? 0 : CountVisibleMeshes(node);
                    var ok = node is not null && actual == expected;
                    partWithin &= ok;
                    checkedObjects++;
                    objects.Add(new { name, configShown = wantShown, expected, found = node is not null, visible = actual, visibleMeshesUnder = visibleMeshes, ok });
                }
            }
            allWithin &= partWithin;
            rows.Add(new { part = parts[i].PartName, index = i, variant = variant.GetValues("name").FirstOrDefault(), snapshotVariant = parts[i].VariantName, hasStackChildBelow = parts[i].HasStackChildBelow, objects, within = partWithin });
        }
        allWithin &= rows.Count > 0 && checkedObjects > 0;
        Failed |= !allWithin;
        return new { variantParts = rows.Count, objectsChecked = checkedObjects, parts = rows, within = allWithin };
    }

    private static ConfigNode? CraftVariantNode(PartDefinition def) =>
        def.SourceNode.Nodes.FirstOrDefault(n => n.Name == "MODULE" && n.GetValues("name").FirstOrDefault()?.Trim() == PartVariantsData.ModuleName
            && n.Nodes.Any(v => v.Name == "VARIANT" && v.Nodes.Any(g => g.Name == "GAMEOBJECTS")));

    private static int CountVisibleMeshes(Node3D node)
    {
        var count = 0;
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D { Mesh: not null } mesh && mesh.IsVisibleInTree())
                count++;
            if (child is Node3D deeper)
                count += CountVisibleMeshes(deeper);
        }
        return count;
    }

    // ---- screenshot camera -----------------------------------------------------------------------------------------------------------

    /// <summary>Places the shot camera for the scenario (call before the camera's last pose).</summary>
    public void PlaceShotCamera(OrbitCamera camera)
    {
        var up = _up().Normalized();
        if (up.LengthSquared() < 0.5)
            return;
        var side = up.Cross(_vessel.Root.GlobalBasis * GodotFrames.Direction(SimVec3.UnitX)).Normalized();
        if (side.LengthSquared() < 0.5)
            side = up.Cross(Vector3.Right).Normalized();
        var back = side.Cross(up).Normalized();
        var nodes = ShotNodes();
        if (nodes.Count == 0)
            return;
        var target = nodes.Aggregate(Vector3.Zero, (a, n) => a + n.GlobalPosition) / nodes.Count;
        if (_scenario == Harness.DeployScenario)
        {
            // In orbit there is no ground to orient by: look from the vessel's own side (body +X), a little from below and ahead, with body +Y up.
            var bodyX = (_vessel.Root.GlobalBasis * GodotFrames.Direction(SimVec3.UnitX)).Normalized();
            var bodyY = (_vessel.Root.GlobalBasis * GodotFrames.Direction(SimVec3.UnitY)).Normalized();
            var bodyZ = (_vessel.Root.GlobalBasis * GodotFrames.Direction(SimVec3.UnitZ)).Normalized();
            if (_closeShot)
            {
                // An antenna is small: look at it from outside the craft (away from the vessel's origin), 1.2 m off and a little above.
                var outward = (target - _vessel.Root.GlobalPosition).Normalized();
                if (outward.LengthSquared() > 0.5)
                {
                    camera.SetFreeView(target + outward * 1.2 + bodyY * 0.5, target, bodyY);
                    return;
                }
            }
            var scale = 1.0;
            camera.SetFreeView(target + (bodyX * 5.0 - bodyY * 1.0 + bodyZ * 1.5) * scale, target, bodyY);
            return;
        }
        var (distance, rise) = _scenario switch
        {
            Harness.ChuteScenario => (16.0, 4.0),
            Harness.LinkedScenario => (5.0, 0.5),
            Harness.VariantsScenario => (9.0, 0.5),
            _ => (28.0, 3.0),
        };
        // An engine's origin is its mount at the top; aim well below it so the shroud and nozzle are in the shot.
        if (_scenario == Harness.VariantsScenario)
            target -= up * 2.5;
        // Plan 766: PERIAPSIS_CHUTE_SHOT="distance:rise:aimUp" (metres) takes the chute picture from elsewhere, e.g. under the open canopy to see its lines.
        if (_scenario == Harness.ChuteScenario && System.Environment.GetEnvironmentVariable("PERIAPSIS_CHUTE_SHOT") is { Length: > 0 } shot)
        {
            var fields = shot.Split(':');
            if (fields.Length == 3
                && double.TryParse(fields[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var shotDistance)
                && double.TryParse(fields[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var shotRise)
                && double.TryParse(fields[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var shotAim))
            {
                distance = shotDistance;
                rise = shotRise;
                target += up * shotAim;
            }
        }
        camera.SetFreeView(target + side * distance + back * (distance * 0.35) + up * rise, target, up);
    }

    private List<Node3D> ShotNodes()
    {
        var nodes = new List<Node3D>();
        for (var i = 0; i < _vessel.PartNodes.Count; i++)
        {
            switch (_scenario)
            {
                case Harness.DeployScenario:
                    // One gear (or else one panel) fills the shot.
                    if (nodes.Count == 0 && _vessel.Deploys[i] is { } d && (d.Spec.IsWheelDeployment || d.TracksSun))
                        nodes.AddRange(d.Targets.Select(t => t.Node));
                    // Plan 1542: a craft with only an antenna, radiator or boom shoots that.
                    if (nodes.Count == 0 && i == _vessel.PartNodes.Count - 1 && _vessel.Deploys.FirstOrDefault(x => x is not null) is { } any)
                    {
                        nodes.AddRange(any.Targets.Select(t => t.Node));
                        _closeShot = true;
                    }
                    break;
                case Harness.ChuteScenario:
                    if (_vessel.Chutes[i] is { } c)
                        nodes.Add(c.Canopy);
                    break;
                case Harness.LinkedScenario:
                    if (_vessel.LinkedMeshes[i] is { } l)
                        nodes.Add(l.Line);
                    break;
                case Harness.VariantsScenario:
                    // The first variant part that is an engine (it has shroud objects), else the first variant part: one part fills the shot.
                    if (nodes.Count == 0 && _vessel.PartDefinitionAt(i) is { } def && CraftVariantNode(def) is not null && PartVisibility.ShroudNames(def).Count > 0)
                        nodes.Add(_vessel.PartNodes[i]);
                    break;
                default:
                    nodes.Add(_vessel.PartNodes[i]);
                    break;
            }
        }
        return nodes;
    }
}
