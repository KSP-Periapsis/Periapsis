// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Verification harness (plan 258 block 6). Runs one fixed scenario on the same session the player drives, with
/// <see cref="FlightControls"/> set through <see cref="DemoFreePlaySession.SetControls"/> exactly as <see cref="FlightInput"/>
/// does (no fake key events), then writes <c>harness-&lt;scenario&gt;.json</c>. The PNG is written by <see cref="Boot"/>.
/// </summary>
/// <remarks>
/// Scenarios: <c>pad-idle</c> (10 s, no controls set at all), <c>launch</c> (throttle 1.0 from t = 0, one stage request
/// at t = 1 s, 30 s) and <c>asymmetric</c> (plan 260: 2 s idle on the pad with a craft that has an off-centre radial part, plus
/// the left/right check of that part, see <see cref="AsymmetricCheck"/>) and <c>terrain</c> (plan 261: 3 s idle on the pad, then the
/// terrain measurements of <see cref="TerrainCheck"/>) and <c>site</c> (plan 262: 3 s idle at <c>-site pad</c> or <c>-site runway</c>, then the
/// facility measurements of <see cref="SiteCheck"/>). The sim step is fixed at 1/60 s so the numbers do not depend on the frame rate.
/// <para>The gravity check compares two directions toward the primary body centre: the snapshot's camera-local vector (mapped
/// through <see cref="GodotFrames.Direction(Float3)"/>) and the vector between the rendered Godot nodes. The second one is
/// what the viewer sees, so an error in the render seam shows up in it.</para>
/// </remarks>
public sealed class Harness
{
    public const string PadIdleScenario = "pad-idle";
    public const string LaunchScenario = "launch";
    public const string AsymmetricScenario = "asymmetric";
    public const string TerrainScenario = "terrain";
    public const string SiteScenario = "site";
    public const double FixedStepSeconds = 1.0 / 60.0;

    private const double LaunchThrottle = 1.0;
    private const double LaunchStageAtSeconds = 1.0;

    private readonly string _scenario;
    private readonly double _endSeconds;
    private readonly DemoFreePlaySession _session;
    private readonly string _craftLabel;
    private readonly string _outDir;
    private readonly Action<string> _log;
    private readonly List<double> _frameMs = new();

    private double _simSeconds;
    private bool _stageRequested;
    private bool _started;
    private double _altitudeStart = double.NaN;
    private double _utStartWorld;
    private double? _utStartPhysics;
    private int _stageStart;
    private int _partCountStart;

    public Harness(string scenario, DemoFreePlaySession session, string craftLabel, string outDir, Action<string> log)
    {
        _scenario = scenario;
        _endSeconds = scenario == LaunchScenario ? 30.0 : scenario == AsymmetricScenario ? 2.0 : scenario == TerrainScenario || scenario == SiteScenario ? 3.0 : 10.0;
        _session = session;
        _craftLabel = craftLabel;
        _outDir = outDir;
        _log = log;
    }

    /// <summary>The scenario name.</summary>
    public string Scenario => _scenario;

    /// <summary>True once the scenario time is reached.</summary>
    public bool Finished => _simSeconds >= _endSeconds - 1e-9;

    /// <summary>Scenario time reached so far, in seconds.</summary>
    public double SimSeconds => _simSeconds;

    /// <summary>Path of the output file for an extension, e.g. <c>png</c>.</summary>
    public string OutputPath(string extension) => Path.Combine(_outDir, $"harness-{_scenario}.{extension}");

    /// <summary>Records the starting state. Call once, before the first step.</summary>
    public void Begin(RenderFrameSnapshot frame)
    {
        if (_started) return;
        _started = true;
        _utStartWorld = _session.UniversalTime;
        _utStartPhysics = _session.PrimaryPhysics?.UniversalTime;
        _altitudeStart = _session.TryGetPrimaryAltitudes(out var radar, out _) ? radar : double.NaN;
        _stageStart = _session.CurrentStage;
        _partCountStart = PartCount(frame);
    }

    /// <summary>
    /// Sets the controls for the next step. The pad-idle scenario sets nothing. The launch scenario sets full throttle every
    /// frame and one stage request on the first step at or after t = 1 s.
    /// </summary>
    public void DriveBeforeStep()
    {
        if (_scenario != LaunchScenario) return;
        var stage = !_stageRequested && _simSeconds >= LaunchStageAtSeconds;
        if (stage) _stageRequested = true;
        var previous = _session.CurrentControls;
        _session.SetControls(new FlightControls(LaunchThrottle, previous.Attitude, StageRequested: stage));
    }

    /// <summary>Advances the scenario clock by the fixed step that was just taken.</summary>
    public void Advance() => _simSeconds += FixedStepSeconds;

    /// <summary>Wall-clock time of one harness frame, in milliseconds.</summary>
    public void RecordFrame(double milliseconds) => _frameMs.Add(milliseconds);

    /// <summary>
    /// Writes the JSON report. Call after the nodes are posed for the final frame, so the gravity check reads the nodes as
    /// they are on screen.
    /// </summary>
    /// <param name="frame">The final captured frame.</param>
    /// <param name="bodyId">Id of the home body.</param>
    /// <param name="bodyNode">Rendered node of the home body, or null.</param>
    /// <param name="vesselRoot">Rendered vessel root.</param>
    /// <param name="resolvedCraft">Craft path the bootstrap resolved, or null.</param>
    /// <param name="camera">The camera, for the asymmetric scenario's screen positions.</param>
    /// <param name="vessel">The rendered vessel, for the asymmetric scenario's part nodes.</param>
    /// <param name="terrain">The terrain scenario's report object (<see cref="TerrainCheck.Report"/>), or null.</param>
    /// <param name="site">The site scenario's report object (<see cref="SiteCheck.Report"/>), or null.</param>
    public void WriteReport(
        RenderFrameSnapshot frame, int bodyId, Node3D? bodyNode, Node3D vesselRoot, string? resolvedCraft,
        Camera3D? camera = null, VesselNodes? vessel = null, object? terrain = null, object? site = null)
    {
        double? gravityAngle = null;
        Vector3? snapshotDown = null;
        Vector3? nodeDown = null;
        RenderBodySnapshot? body = null;
        foreach (var b in frame.Bodies)
        {
            if (b.Id == bodyId)
            {
                body = b;
                break;
            }
        }
        if (frame.Vessels.Count > 0 && body is { } bd && bodyNode is not null)
        {
            var v = frame.Vessels[0];
            var c = bd.CameraLocalPosition;
            var p = v.CameraLocalPosition;
            snapshotDown = GodotFrames.Direction(new Float3(c.X - p.X, c.Y - p.Y, c.Z - p.Z));
            nodeDown = bodyNode.GlobalPosition - vesselRoot.GlobalPosition;
            var cos = snapshotDown.Value.Normalized().Dot(nodeDown.Value.Normalized());
            gravityAngle = Math.Acos(Math.Clamp(cos, -1.0, 1.0)) * 180.0 / Math.PI;
        }

        var radar = _session.TryGetPrimaryAltitudes(out var r, out _) ? r : double.NaN;
        var verticalSpeed = _session.BuildFlightHudSnapshot() is { } hud ? hud.VerticalSpeedMetresPerSecond : double.NaN;

        var sorted = _frameMs.OrderBy(x => x).ToList();
        var mean = _frameMs.Count > 0 ? _frameMs.Average() : double.NaN;
        var max = _frameMs.Count > 0 ? _frameMs.Max() : double.NaN;
        var p95 = sorted.Count > 0 ? sorted[(int)Math.Min(sorted.Count - 1, Math.Floor(sorted.Count * 0.95))] : double.NaN;

        var asymmetric = _scenario == AsymmetricScenario && camera is not null && vessel is not null
            ? AsymmetricCheck.Measure(frame, camera, vessel)
            : null;

        var report = new
        {
            scenario = _scenario,
            craft = resolvedCraft ?? _craftLabel,
            simSeconds = Round(_simSeconds),
            frames = _frameMs.Count,
            utStartWorld = Round(_utStartWorld),
            utEndWorld = Round(_session.UniversalTime),
            utStartPhysics = _utStartPhysics is { } ups ? Round(ups) : (double?)null,
            utEndPhysics = _session.PrimaryPhysics is { } upe ? Round(upe.UniversalTime) : (double?)null,
            altitudeStartMetres = Round(_altitudeStart),
            altitudeEndMetres = Round(radar),
            verticalSpeedEndMetresPerSecond = Round(verticalSpeed),
            stageStart = _stageStart,
            stage = _session.CurrentStage,
            partCountStart = _partCountStart,
            partCount = PartCount(frame),
            frameTimeMeanMs = Round(mean, 3),
            frameTimeMaxMs = Round(max, 3),
            frameTimeP95Ms = Round(p95, 3),
            gravityAngleDeg = gravityAngle is { } ga ? Round(ga) : (double?)null,
            gravitySnapshotDown = snapshotDown is { } sd ? new[] { Round(sd.X), Round(sd.Y), Round(sd.Z) } : null,
            gravityNodeDown = nodeDown is { } nd ? new[] { Round(nd.X), Round(nd.Y), Round(nd.Z) } : null,
            asymmetric,
            terrain,
            site,
        };

        Directory.CreateDirectory(_outDir);
        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(OutputPath("json"), json + "\n");
        _log($"[Periapsis.Godot] harness {_scenario}: UT {report.utEndWorld} s, altitude {report.altitudeEndMetres} m, "
            + $"vertical {report.verticalSpeedEndMetresPerSecond} m/s, gravity {report.gravityAngleDeg} deg -> {OutputPath("json")}");
        if (asymmetric is not null)
        {
            _log($"[Periapsis.Godot] asymmetric: part {asymmetric.PartName} body X {asymmetric.BodyPosition[0]} m; expected side "
                + $"{asymmetric.ExpectedSide}, rendered side {asymmetric.RenderedSide}, screen x {asymmetric.PartScreenX} vs vessel "
                + $"{asymmetric.VesselScreenX}; agree {asymmetric.Agree}");
        }
    }

    private static int PartCount(RenderFrameSnapshot frame) =>
        frame.Vessels.Count > 0 && frame.Vessels[0].Parts is { } parts ? parts.Count : 0;

    /// <summary>Rounds for the report; non-finite values become null (JSON has no NaN).</summary>
    private static double? Round(double value, int digits = 4) =>
        double.IsFinite(value) ? Math.Round(value, digits, MidpointRounding.AwayFromZero) : null;
}
