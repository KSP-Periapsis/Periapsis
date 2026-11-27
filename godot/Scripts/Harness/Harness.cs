// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Periapsis.Data.Scene;
using Periapsis.Sim.Frames;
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
/// facility measurements of <see cref="SiteCheck"/>) and <c>contacts</c> (plan 263: 2 s idle at <c>-site pad</c> or <c>-site runway</c> with the
/// contact and wheel-load readout of that moment; on the runway the run goes on, full throttle, for 20 s more and the report adds how far the
/// craft is from the runway centreline and its heading) and <c>gimbal</c> and <c>wheels</c> (plan 264: the part-state measurements of <see cref="PartStateCheck"/>;
/// <c>pad-idle</c> also reports the launch clamp feet) and <c>deploy</c>, <c>chute</c>, <c>linked</c>, <c>variants</c> and <c>heat</c> (plan 265: the part-animation measurements of <see cref="AnimationCheck"/>) and <c>manoeuvre</c> (plan 270: <see cref="Map.ManoeuvreCheck"/>, <c>-site orbit</c>) and <c>navball</c> (plan 266: <see cref="NavballCheck"/>, with <c>-site orbit</c> or <c>-site pad</c>) and <c>staging</c>, <c>warp</c> (<c>-site orbit</c> or <c>pad</c>) and <c>resources</c> (plan 267: <see cref="StagingCheck"/>, <see cref="WarpCheck"/>, <see cref="ResourcesCheck"/>). The sim step is fixed at 1/60 s so the numbers do not depend on the frame rate.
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
    /// <summary>Plan 339: ground pictures of any body with terrain (<c>-look-body &lt;id&gt;</c>).</summary>
    public const string BodyLookScenario = "bodylook";
    /// <summary>Plan 346: the placed surface objects (<see cref="SurfaceObjectsCheck"/>).</summary>
    public const string SurfaceObjectsScenario = "surface-objects";

    /// <summary>Plan 280: the sun's shadows at four camera distances (<see cref="LookCheck"/>).</summary>
    public const string ShadowsScenario = "shadows";

    /// <summary>Plan 283: the sky from the ground to space and the shadow frame cost (<see cref="AtmosphereCheck"/>).</summary>
    public const string AtmosphereScenario = "atmosphere";

    /// <summary>Plan 280: grass between the buildings and tarmac on the paved areas (<see cref="LookCheck"/>).</summary>
    public const string GrassScenario = "grass";

    /// <summary>Plan 356: the space-centre grass against the terrain's grass at the same pixels, sun and sky, with the site shown and hidden (<see cref="LookCheck"/>).</summary>
    public const string GrassColourScenario = "grasscolour";

    /// <summary>Plan 312: decals against the ground they lie on, flicker counted over a slow camera drift (<see cref="LookCheck"/>).</summary>
    public const string DecalFightScenario = "decalfight";

    /// <summary>Plan 398: the animated facilities (<see cref="LookCheck"/>, partial <c>LookCheck.Animation.cs</c>).</summary>
    public const string FacilityAnimationScenario = "facility-animation";

    /// <summary>Plan 280: the gear lights at night (<see cref="LookCheck"/>).</summary>
    public const string GearLightsScenario = "gearlights";
    public const string ContactsScenario = "contacts";
    public const string GimbalScenario = "gimbal";
    public const string WheelsScenario = "wheels";
    public const string DeployScenario = "deploy";
    public const string ChuteScenario = "chute";
    public const string LinkedScenario = "linked";
    public const string VariantsScenario = "variants";
    public const string HeatScenario = "heat";
    public const string NavballScenario = "navball";
    public const string StagingScenario = "staging";
    public const string WarpScenario = "warp";
    public const string ResourcesScenario = "resources";
    public const string PartWindowScenario = "partwindow";
    public const string MessagesScenario = "messages";
    /// <summary>Plan 321: the HUD's clear centre and the warp bar's size (<see cref="HudLayoutCheck"/>); the burn arc itself is measured in the manoeuvre scenario.</summary>
    public const string HudLayoutScenario = "hud-layout";
    /// <summary>Plan 1797: the flight's tool rail on the pad and in the map at the process's <c>--resolution</c>, with <c>-rail-extra N</c> extra buttons (<see cref="RailFitCheck"/>).</summary>
    public const string RailFitScenario = "rail-fit";
    public const string AscentScenario = "ascent";
    /// <summary>Plan 277: the effects scenarios (<see cref="EffectsCheck"/>): plumes (flown to 30 km by the ascent script), smoke and rcs.</summary>
    public const string PlumesScenario = EffectsCheck.PlumesScenario;
    public const string SmokeScenario = EffectsCheck.SmokeScenario;
    public const string RcsScenario = EffectsCheck.RcsScenario;
    /// <summary>Plan 269: the map view (<see cref="Map.MapCheck"/>), run with <c>-site orbit</c>; it ends itself when its measurements are done.</summary>
    public const string MapScenario = "map";
    /// <summary>Plan 270: manoeuvre nodes in the map (<see cref="Map.ManoeuvreCheck"/>), run with <c>-site orbit</c>; it ends itself when its measurements are done.</summary>
    public const string ManoeuvreScenario = "manoeuvre";
    /// <summary>Plan 270: the longest the manoeuvre scenario runs, in seconds of scenario time (the coast to the node is warped).</summary>
    public const double ManoeuvreMaxSeconds = 900.0;
    /// <summary>Plan 268: the longest the ascent runs, in seconds of scenario time (a warped coast takes fewer frames than sim seconds); the run ends itself at orbit.</summary>
    public const double AscentMaxSeconds = 1500.0;
    /// <summary>Plan 267: the longest the staging, warp and resources scenarios run; each ends itself when its measurement is done.</summary>
    public const double UiScenarioMaxSeconds = 30.0;

    /// <summary>Plan 384: the map scenario runs longer (the encounter and path-menu phases, with a warp of a few real seconds).</summary>
    public const double MapMaxSeconds = 80.0;
    /// <summary>Plan 266: the navball scenario's longest run (the orbit holds end it early once settled; see <see cref="NavballCheck"/>), and its pad run.</summary>
    public const double NavballOrbitMaxSeconds = 2.0 * NavballCheck.SettleTimeoutSeconds + 10.0;
    public const double NavballPadSeconds = 6.0;
    /// <summary>Plan 265: how long each part-animation scenario runs (the deploy one covers a retract and an extend of the gear, and the panels' 5 s).</summary>
    public const double DeploySeconds = 14.0;
    public static readonly double ChuteSeconds = AnimationCheck.ChuteLook ? AnimationCheck.ChuteLookSeconds : 3.6;
    public const double LinkedSeconds = 1.0;
    public const double VariantsSeconds = 1.0;
    public const double HeatSeconds = 1.8;
    /// <summary>Plan 264: when the wheels scenario starts its roll (the settle time), and how long it rolls.</summary>
    public const double WheelsSettleSeconds = 2.0;
    public const double WheelsRollSeconds = 8.0;
    public const double GimbalSeconds = 6.0;
    public const double ContactsSettleSeconds = 2.0;
    private readonly double _settleSeconds;
    public const double ContactsRollSeconds = 25.0;
    /// <summary>
    /// Plan 1485: the sim seconds of one harness frame: one physics tick of the game's own rate (50 Hz unless <c>-physics-hz</c> says otherwise), set when the session is built.
    /// It was 1/60 s before the plan, so the harness did not measure what the game runs.
    /// </summary>
    public static double FixedStepSeconds { get; set; } = Periapsis.Sim.Time.PhysicsTick.DefaultSeconds;

    // Plan 470: PERIAPSIS_LAUNCH_THROTTLE=<0..1> flies the launch scenario at a throttle other than full (a helicopter's blades reach full pitch at a fifth of the throttle).
    private static readonly double LaunchThrottle = double.TryParse(System.Environment.GetEnvironmentVariable("PERIAPSIS_LAUNCH_THROTTLE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var launchThrottle)
        ? System.Math.Clamp(launchThrottle, 0.0, 1.0) : 1.0;
    private const double LaunchStageAtSeconds = 1.0;

    private readonly string _scenario;
    private double _endSeconds;
    private readonly DemoFreePlaySession _session;
    private readonly string _craftLabel;
    private readonly string _outDir;
    private readonly Action<string> _log;
    private readonly List<double> _frameMs = new();
    private readonly List<double> _probeMs = new();
    private readonly List<double> _gpuMs = new();
    private readonly List<double> _renderCpuMs = new();
    private readonly List<double> _plumeMs = new();
    private readonly List<double> _smokeMs = new();
    private readonly string _site;
    private SpaceCentreSiteFrame? _runwayFrame;
    private (double X, double Y, double Z) _end09, _end27;
    private Dictionary<string, object?>? _settle;
    private bool _settleTaken;
    private readonly List<Dictionary<string, object?>> _trace = new();
    private readonly List<Dictionary<string, object?>> _launchTrace = new();
    // Plan 2088: PERIAPSIS_LAUNCH_STEER=<start s>,<length s>,<pitch rate rad/s> holds a pitch command in the launch scenario, and PivotReader reads what the head draws
    // (the vessel root, the top and bottom parts) every frame from the start of the steer to 3 s after its release (the report's pivotTrace).
    private static readonly double[] LaunchSteer = ParseLaunchSteer(System.Environment.GetEnvironmentVariable("PERIAPSIS_LAUNCH_STEER"));
    private readonly List<Dictionary<string, object?>> _pivotTrace = new();
    public Func<Dictionary<string, object?>?>? PivotReader { get; set; }

    private static double[] ParseLaunchSteer(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return Array.Empty<double>();
        var parts = text.Split(',');
        var numbers = new double[parts.Length];
        if (parts.Length != 3)
            return Array.Empty<double>();
        for (var i = 0; i < parts.Length; i++)
        {
            if (!double.TryParse(parts[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out numbers[i]))
                return Array.Empty<double>();
        }
        return numbers;
    }
    // Plan 289: every roll step, whether any wheel reported the terrain as its surface, and how far along the strip the last all-paving step was.
    private int _rollSteps, _rollStepsOnTerrain;
    private double? _lastAllPavingMetres;
    private string _firstTerrainStep = "none";

    private double _simSeconds;
    private bool _stageRequested;
    private readonly double _stageEverySeconds = double.TryParse(System.Environment.GetEnvironmentVariable("PERIAPSIS_LAUNCH_STAGE_EVERY"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var every) ? every : 0.0;
    private int _extraStages;
    private bool _started;
    private double _altitudeStart = double.NaN;
    private double _utStartWorld;
    private double? _utStartPhysics;
    // Plan 584: trace lines per simulated second of the contacts scenario (PERIAPSIS_CONTACTS_TRACE_RATE, default 1).
    private readonly double _traceRate = double.TryParse(System.Environment.GetEnvironmentVariable("PERIAPSIS_CONTACTS_TRACE_RATE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var r) && r >= 1 ? System.Math.Round(r) : 1.0;
    private int _stageStart;
    private int _partCountStart;

    public Harness(string scenario, DemoFreePlaySession session, string craftLabel, string outDir, Action<string> log, string site = "pad", double settleSeconds = ContactsSettleSeconds)
    {
        _scenario = scenario;
        _site = site;
        _settleSeconds = settleSeconds;
        _endSeconds = CheatsCheck.IsScenario(scenario) ? CheatsCheck.ScenarioSeconds : KalCheck.IsScenario(scenario) ? KalCheck.ScenarioSeconds : ScienceCheck.IsScenario(scenario) ? ScienceCheck.ScenarioSeconds :LandingCheck.IsScenario(scenario) ? LandingCheck.ScenarioSeconds : Iva.IvaCheck.IsScenario(scenario) ? Iva.IvaCheck.ScenarioSeconds : scenario == MapScenario ? MapMaxSeconds : FuelFlowCheck.IsScenario(scenario) ? FuelFlowCheck.ScenarioSeconds : TransferCheck.IsScenario(scenario) ? TransferCheck.ScenarioSeconds : RoverTerrainCheck.IsScenario(scenario) ? RoverTerrainCheck.ScenarioSeconds : PrecisionCheck.IsScenario(scenario) ? PrecisionCheck.ScenarioSeconds : VesselsCheck.IsScenario(scenario) ? VesselsCheck.ScenarioSeconds : EvaCheck.IsScenario(scenario) ? EvaCheck.ScenarioSeconds : AsymmetricPhysicsCheck.IsScenario(scenario) ? AsymmetricPhysicsCheck.ScenarioSeconds : TurnCheck.IsScenario(scenario) ? TurnCheck.ScenarioSeconds : AeroStressCheck.IsScenario(scenario) ? AeroStressCheck.ScenarioSeconds : WreckCheck.IsScenario(scenario) ? WreckCheck.ScenarioSeconds : CrashCheck.IsScenario(scenario) ? CrashCheck.ScenarioSeconds : SurfaceCheck.IsScenario(scenario) ? SurfaceCheck.ScenarioSeconds : GimbalSenseCheck.IsScenario(scenario) ? GimbalSenseCheck.ScenarioSeconds : GlowCheck.IsScenario(scenario) ? GlowCheck.ScenarioSeconds : MapPlumeCheck.IsScenario(scenario) ? MapPlumeCheck.SecondsFor(site) : Periapsis.Sim.Presentation.Mods.ModHeads.FindScenario(scenario) is { } modScenario ? modScenario.Seconds :SoundCheck.IsScenario(scenario) ? SoundCheck.ScenarioSeconds : MirrorParityCheck.IsScenario(scenario) ? MirrorParityCheck.ScenarioSeconds : scenario == PlumesScenario ? AscentMaxSeconds : scenario == SmokeScenario ? EffectsCheck.SmokeScenarioSeconds : scenario == RcsScenario ? EffectsCheck.RcsScenarioSeconds : scenario is StagingScenario or WarpScenario or ResourcesScenario or PartWindowScenario or MessagesScenario or MapScenario or HudLayoutScenario or RailFitScenario ? UiScenarioMaxSeconds : scenario == ManoeuvreScenario ? ManoeuvreMaxSeconds : scenario == AscentScenario ? AscentMaxSeconds : scenario == NavballScenario ? (site == "orbit" ? NavballOrbitMaxSeconds : NavballPadSeconds + (NavballCheck.LookEnabled ? NavballCheck.LookSeconds : 0.0)) : scenario == DeployScenario ? DeploySeconds : scenario == ChuteScenario ? ChuteSeconds : ShadeRayCheck.IsScenario(scenario) ? ShadeRayCheck.ScenarioSeconds : scenario == LinkedScenario ? LinkedSeconds
            : scenario == VariantsScenario ? VariantsSeconds : scenario == HeatScenario ? HeatSeconds : scenario == GimbalScenario ? GimbalSeconds : scenario == WheelsScenario ? WheelsSettleSeconds + WheelsRollSeconds : scenario == ContactsScenario ? settleSeconds + (site == "runway" ? ContactsRollSeconds : 0.0)
            : scenario == LaunchScenario ? 30.0 : scenario == AsymmetricScenario ? 2.0 : scenario == TerrainScenario || scenario == BodyLookScenario || scenario == SurfaceObjectsScenario || scenario == SiteScenario || scenario is ShadowsScenario or GrassScenario or GrassColourScenario or GearLightsScenario or AtmosphereScenario or DecalFightScenario or FacilityAnimationScenario ? 3.0 : 10.0;
        // Plan 473: PERIAPSIS_HARNESS_SECONDS=<s> overrides how long the scenario runs (the picture scripts of FxShots).
        if (double.TryParse(System.Environment.GetEnvironmentVariable("PERIAPSIS_HARNESS_SECONDS"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var overrideSeconds) && overrideSeconds > 0)
            _endSeconds = overrideSeconds;
        _session = session;
        _craftLabel = craftLabel;
        _outDir = outDir;
        _log = log;
    }

    /// <summary>The scenario name.</summary>
    public string Scenario => _scenario;

    /// <summary>For the wheels scenario: when the roll starts.</summary>
    public double RollStartSeconds => WheelsSettleSeconds;

    /// <summary>Ends the scenario at the current time (a scenario that finishes when its measurement is done, plan 266).</summary>
    public void FinishNow() => _endSeconds = _simSeconds;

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
        if (_scenario == ContactsScenario && _site == "runway" && _simSeconds >= _settleSeconds - 1e-9)
        {
            // Full throttle down the strip after the settle, one stage request to light the engines; no steering.
            var lightEngines = !_stageRequested;
            _stageRequested = true;
            if (!_sidewaysDone && _simSeconds >= _settleSeconds + 0.5 && System.Environment.GetEnvironmentVariable("PERIAPSIS_CONTACTS_SIDEWAYS") is { } sideways)
            {
                _sidewaysDone = true;
                SendSideways(sideways);
            }
            // Plan 584: PERIAPSIS_CONTACTS_THROTTLE and PERIAPSIS_CONTACTS_YAW (steer, -1..1) drive the craft slowly off the strip's side.
            var throttle = double.TryParse(System.Environment.GetEnvironmentVariable("PERIAPSIS_CONTACTS_THROTTLE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var envThrottle) ? envThrottle : 1.0;
            var yaw = double.TryParse(System.Environment.GetEnvironmentVariable("PERIAPSIS_CONTACTS_YAW"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var envYaw) ? envYaw : 0.0;
            _session.SetControls(new FlightControls(throttle, _session.CurrentControls.Attitude, 0.0, yaw, 0.0, StageRequested: lightEngines));
            return;
        }
        if (_scenario == GimbalScenario || _scenario == WheelsScenario)
        {
            // Plan 264. gimbal: full throttle, stage at 1 s, pitch held (the nose-up key through the shared input rules, as Boot's
            // FlightInput does it). wheels: after the settle, full throttle with one stage request and yaw held (the steering key).
            var rolling = _scenario == GimbalScenario || _simSeconds >= WheelsSettleSeconds - 1e-9;
            if (!rolling) return;
            var stageNow = !_stageRequested && (_scenario == WheelsScenario || _simSeconds >= LaunchStageAtSeconds);
            if (stageNow) _stageRequested = true;
            var keys = FlightInputRules.Evaluate(new FlightInputFrame
            {
                PitchNoseUpHeld = _scenario == GimbalScenario,
                YawPositiveHeld = _scenario == WheelsScenario,
                DeltaTime = FixedStepSeconds,
                PreviousThrottle = LaunchThrottle,
                CurrentWarp = 1.0,
            });
            var held = _session.CurrentControls;
            _session.SetControls(new FlightControls(LaunchThrottle, held.Attitude, keys.PitchRate, keys.YawRate, keys.RollRate, StageRequested: stageNow));
            return;
        }
        if (_scenario != LaunchScenario) return;
        var stage = !_stageRequested && _simSeconds >= LaunchStageAtSeconds;
        if (stage) _stageRequested = true;
        // Plan 391: PERIAPSIS_LAUNCH_STAGE_EVERY=<seconds> presses stage again every that many seconds after the first (a many-stage craft's ascent for profiling).
        if (!stage && _stageEverySeconds > 0 && _simSeconds >= LaunchStageAtSeconds + _stageEverySeconds * (_extraStages + 1))
        {
            stage = true;
            _extraStages++;
        }
        var previous = _session.CurrentControls;
        var steerPitch = LaunchSteer.Length == 3 && _simSeconds >= LaunchSteer[0] && _simSeconds < LaunchSteer[0] + LaunchSteer[1] ? LaunchSteer[2] : 0.0;
        _session.SetControls(new FlightControls(LaunchThrottle, previous.Attitude, steerPitch, 0.0, 0.0, StageRequested: stage));
    }

    /// <summary>Advances the scenario clock by the fixed step that was just taken.</summary>
    public void Advance()
    {
        _simSeconds += FixedStepSeconds;
        if (_session.LastFacilityProbeResult is not null)
            _probeMs.Add(_session.LastFacilityProbeMilliseconds);
        if (_scenario == ContactsScenario && !_settleTaken && _simSeconds >= _settleSeconds - 1e-9)
        {
            _settleTaken = true;
            _settle = ContactsReading();
        }
        if (_simSeconds >= _profileDue && System.Environment.GetEnvironmentVariable("PERIAPSIS_CONTACTS_PROFILE") == "1")
        {
            _profileDue = double.MaxValue;
            _settle ??= new Dictionary<string, object?>();
            _settle["crossSection"] = CrossSection();
        }
        if (_scenario == ContactsScenario && _site == "runway" && _simSeconds >= _settleSeconds + 1.0 && ContactsReading() is { } step)
        {
            _rollSteps++;
            var sources = _session.ContactReadouts.Where(e => e.InContact).Select(e => e.SurfaceSource).ToList();
            var along = step.TryGetValue("distanceAlongRunwayFromEnd09Metres", out var al) && al is double dd ? dd : double.NaN;
            if (sources.Any(x => x == "terrain"))
            {
                _rollStepsOnTerrain++;
                if (_firstTerrainStep == "none") _firstTerrainStep = $"t={_simSeconds:F2} s, {along:F1} m along";
            }
            else if (sources.Count > 0)
                _lastAllPavingMetres = along;
        }
        // Plan 470: one line per half second of the launch scenario (altitude, vertical speed, attitude, turn rate), so a craft that lifts and then falls shows both.
        if (_scenario == LaunchScenario && System.Math.Abs(_simSeconds * 2.0 - System.Math.Round(_simSeconds * 2.0)) < FixedStepSeconds
            && _session.BuildFlightHudSnapshot() is { } launchHud)
        {
            var w = _session.AngularVelocity;
            _launchTrace.Add(new Dictionary<string, object?>
            {
                ["t"] = Round(_simSeconds, 2),
                ["alt"] = _session.TryGetPrimaryAltitudes(out var launchRadar, out _) ? Round(launchRadar, 2) : null,
                ["vs"] = Round(launchHud.VerticalSpeedMetresPerSecond, 2),
                ["pitch"] = Round(launchHud.PitchDegrees, 1),
                ["roll"] = Round(launchHud.RollDegrees, 1),
                ["w"] = new[] { Round(w.X, 3), Round(w.Y, 3), Round(w.Z, 3) },
            });
        }
        // Plan 2088: what is drawn, every frame of the steer and for 3 s after it (see LaunchSteer).
        if (_scenario == LaunchScenario && LaunchSteer.Length == 3 && PivotReader is not null
            && _simSeconds >= LaunchSteer[0] - 0.5 && _simSeconds <= LaunchSteer[0] + LaunchSteer[1] + 3.0 && PivotReader() is { } pivot)
        {
            var spin = _session.AngularVelocity;
            pivot["t"] = Round(_simSeconds, 3);
            pivot["w"] = new[] { Round(spin.X, 4), Round(spin.Y, 4), Round(spin.Z, 4) };
            _pivotTrace.Add(pivot);
        }
        // One line per simulated second of the contacts scenario: where the craft is, and what its wheels stand on.
        if (_scenario == ContactsScenario && System.Math.Abs(_simSeconds * _traceRate - System.Math.Round(_simSeconds * _traceRate)) < FixedStepSeconds * 0.5 * _traceRate
            && ContactsReading() is { } line)
        {
            line.Remove("describe");
            // Plan 584: each wheel's source, compression and load, to see one leave the paving and keep its support.
            line["wheelDetail"] = string.Join(" | ", _session.ContactReadouts.Select(e => $"{e.PartId}:{e.SurfaceSource}:{(e.InContact ? "c" : "-")}:{e.CompressionMetres:F3}/{e.TravelMetres:F2}:{e.LoadNewtons:F0}"));
            line.Remove("wheelLoadsNewtons");
            line["wheelSources"] = string.Join(",", _session.ContactReadouts.Select(e => e.SurfaceSource));
            line["siteAboveTerrainMetres"] = _session.SiteSurfaceAboveTerrainMetres() is { } above ? Round(above, 3) : null;
            _trace.Add(line);
        }
    }

    /// <summary>Gives the contacts scenario the runway's centreline: the site frame and the End09 and End27 marker offsets (site-local).</summary>
    public void ConfigureRunway(SpaceCentreSiteFrame frame, (double X, double Y, double Z) end09, (double X, double Y, double Z) end27)
    {
        _runwayFrame = frame;
        _end09 = end09;
        _end27 = end27;
    }

    /// <summary>The contact and wheel-load readout now: the shared describe text and the numbers it carries.</summary>
    private Dictionary<string, object?> ContactsReading()
    {
        var reading = new Dictionary<string, object?>
        {
            ["seconds"] = Round(_simSeconds),
            ["facilityCollisionReady"] = _session.FacilityCollisionReady,
            ["launchSite"] = _session.PrimaryLaunchSite,
            ["describe"] = SessionDiagnostics.DescribeContacts(_session),
        };
        if (_session.TryGetPrimaryContactRadius(out var contactRadius))
            reading["contactRadiusMetres"] = Round(contactRadius, 4);
        reading["restingSurfaceRadiusMetres"] = Round(_session.RestingFacilitySurfaceRadiusMetres, 4);
        var elements = _session.ContactReadouts;
        reading["loadedCount"] = _session.LastContactSummary.LoadedContactCount;
        reading["elementCount"] = elements.Count;
        reading["wheelLoadsNewtons"] = elements.Select(e => new { part = e.PartId, kind = e.Kind.ToString(), inContact = e.InContact, loadNewtons = Round(e.LoadNewtons, 1), source = e.SurfaceSource }).ToList();
        reading["totalLoadNewtons"] = Round(elements.Sum(e => e.LoadNewtons), 1);
        if (_session.TryPrimaryPhys(out var phys, out var body))
        {
            var theta = body.RotationAngleAt(_session.UniversalTime);
            var com = BodyFixedFrame.FromInertial(phys.Position, theta);
            reading["vesselRadiusMetres"] = Round(com.Magnitude, 4);
            reading["weightNewtons"] = Round(phys.Mass * body.Mu / phys.Position.SqrMagnitude, 1);
            reading["landed"] = _session.IsLanded;
            reading["crashed"] = _session.IsCrashed;
            if (_runwayFrame is { } frame)
            {
                var a = frame.LocalToBodyFixed(_end09);
                var b = frame.LocalToBodyFixed(_end27);
                var pa = new Vec3(a.X, a.Y, a.Z);
                var pb = new Vec3(b.X, b.Y, b.Z);
                var up = com.Normalized;
                var along = pb - pa;
                along = (along - up * Vec3.Dot(along, up)).Normalized;
                var left = Vec3.Cross(up, along);
                reading["lateralOffsetFromCentrelineMetres"] = Round(Vec3.Dot(com - pa, left), 3);
                reading["distanceAlongRunwayFromEnd09Metres"] = Round(Vec3.Dot(com - pa, along), 2);
                var attitude = (Quat.FromAxisAngle(Vec3.UnitZ, -theta) * _session.EffectiveAttitude).Normalized;
                var nose = attitude.Rotate(Vec3.UnitZ);
                reading["noseHeadingDegrees"] = Round(frame.HeadingDegrees(new Periapsis.Data.Geometry.Vec3d(nose.X, nose.Y, nose.Z)), 3);
                var v = BodyFixedFrame.FromInertial(phys.Velocity - BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod), theta);
                reading["groundSpeedMetresPerSecond"] = Round(v.Magnitude, 3);
                if (v.Magnitude > 0.5)
                    reading["velocityHeadingDegrees"] = Round(frame.HeadingDegrees(new Periapsis.Data.Geometry.Vec3d(v.X, v.Y, v.Z)), 3);
            }
        }
        return reading;
    }

    private bool _sidewaysDone;
    private double _profileDue = double.MaxValue;

    /// <summary>Plan 584: PERIAPSIS_CONTACTS_SIDEWAYS="speed,lateral": puts the craft that many metres left of where it settled, nose to the left, rolling at that speed, so it drives off the strip's side.</summary>
    private void SendSideways(string spec)
    {
        var parts = spec.Split(',');
        var speed = double.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture);
        var lateral = double.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
        if (!_session.TryPrimaryPhys(out var phys, out var body))
            return;
        var theta = body.RotationAngleAt(_session.UniversalTime);
        var com = BodyFixedFrame.FromInertial(phys.Position, theta);
        var up = com.Normalized;
        var a = _runwayFrame!.LocalToBodyFixed(_end09);
        var b = _runwayFrame!.LocalToBodyFixed(_end27);
        var along = new Vec3(b.X - a.X, b.Y - a.Y, b.Z - a.Z);
        along = (along - up * Vec3.Dot(along, up)).Normalized;
        var left = Vec3.Cross(up, along);
        // Stand mid-strip (400 m from the west end), `lateral` m to the left of the centreline, 3 m above the paving's top at the threshold; it drops onto whatever is there.
        var threshold = new Vec3(a.X, a.Y, a.Z);
        var target = (threshold + along * 400.0 + left * lateral).Normalized * (threshold.Magnitude + (double.TryParse(System.Environment.GetEnvironmentVariable("PERIAPSIS_CONTACTS_DROP"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var drop) ? drop : 3.0));
        _profileDue = _simSeconds + 1.0;
        var attitude = (Quat.FromAxisAngle(Vec3.UnitZ, -theta) * _session.EffectiveAttitude).Normalized;
        var nose = attitude.Rotate(Vec3.UnitZ);
        Quat best = attitude;
        var bestDot = double.MinValue;
        foreach (var sign in new[] { -1.0, 1.0 })
        {
            var turned = (Quat.FromAxisAngle(up, sign * System.Math.PI / 2) * attitude).Normalized;
            var d = Vec3.Dot(turned.Rotate(Vec3.UnitZ), left);
            if (d > bestDot) { bestDot = d; best = turned; }
        }
        var noseNow = best.Rotate(Vec3.UnitZ);
        var inertialPos = BodyFixedFrame.ToInertial(target, theta);
        var velocityBody = noseNow * speed;
        var inertialVel = BodyFixedFrame.ToInertial(velocityBody, theta) + BodyFixedFrame.SurfaceVelocity(inertialPos, body.RotationPeriod);
        _session.SetPrimaryPhysics(phys with { Position = inertialPos, Velocity = inertialVel });
        _session.SetPrimaryAttitude((Quat.FromAxisAngle(Vec3.UnitZ, theta) * best).Normalized);
    }

    /// <summary>Plan 584: the facility surfaces straight down across the craft's lateral line (one per metre): height over the drawn terrain, normal tilt, shape, ground tag.</summary>
    private List<string> CrossSection()
    {
        var lines = new List<string>();
        if (_session.FacilityProbe is not { } probe || !_session.TryPrimaryPhys(out var phys, out var body) || _runwayFrame is not { } frame)
            return lines;
        var theta = body.RotationAngleAt(_session.UniversalTime);
        var com = BodyFixedFrame.FromInertial(phys.Position, theta);
        var up = com.Normalized;
        var a = frame.LocalToBodyFixed(_end09);
        var b = frame.LocalToBodyFixed(_end27);
        var along = new Vec3(b.X - a.X, b.Y - a.Y, b.Z - a.Z);
        along = (along - up * Vec3.Dot(along, up)).Normalized;
        var left = Vec3.Cross(up, along);
        for (var lateral = -60; lateral <= 60; lateral++)
        {
            var from = com + left * lateral + up * 6.0;
            var terrainRadius = double.NaN;
            var (lat, lon, _) = BodyFixedFrame.ToElevationSpherical(from);
            if (body.EquatorialRadius is > 0)
                terrainRadius = Periapsis.Sim.Bodies.SurfaceQuery.ContactRadius(body, _session.ElevationSampler, lat, lon);
            if (probe.World.TryRaycast(from, -up, 20.0, out var hit, 0.0))
            {
                var shape = probe.World.Shapes[hit.ShapeIndex];
                lines.Add($"lat {lateral,4}: hit {hit.Point.Magnitude - terrainRadius:F2} above terrain, up.n {Vec3.Dot(hit.Normal.Normalized, up):F2}, {shape.Name}{(shape.IsGround ? " [ground]" : "")}");
            }
            else
                lines.Add($"lat {lateral,4}: no facility surface; terrain at {terrainRadius - com.Magnitude:F2} rel to com");
        }
        return lines;
    }

    private double? RunwayLengthMetres()
    {
        if (_runwayFrame is not { } frame) return null;
        var a = frame.LocalToBodyFixed(_end09);
        var b = frame.LocalToBodyFixed(_end27);
        return Round(new Vec3(b.X - a.X, b.Y - a.Y, b.Z - a.Z).Magnitude, 1);
    }

    /// <summary>Wall-clock time of one harness frame, in milliseconds.</summary>
    public void RecordFrame(double milliseconds) => _frameMs.Add(milliseconds);

    private readonly List<double> _wallMs = new();
    private long _drawCalls, _objects, _nodes;

    /// <summary>Plan 391: the renderer's draw calls and objects of the last frame and the tree's node count (the last frame's values are reported).</summary>
    public void RecordScene(long drawCalls, long objects, long nodes)
    {
        _drawCalls = drawCalls;
        _objects = objects;
        _nodes = nodes;
    }

    /// <summary>Plan 391: the wall time from the start of one frame to the start of the next, milliseconds (the frame rate the player sees).</summary>
    public void RecordWall(double milliseconds) => _wallMs.Add(milliseconds);

    /// <summary>Plan 283: the renderer's own measure of this frame (the GPU's time and the CPU's render time), milliseconds.</summary>
    public void RecordRender(double gpuMilliseconds, double cpuMilliseconds)
    {
        _gpuMs.Add(gpuMilliseconds);
        _renderCpuMs.Add(cpuMilliseconds);
    }

    /// <summary>Plan 277: the wall time of this frame's plume updates and of its smoke and RCS puff update, milliseconds.</summary>
    public void RecordEffects(double plumeMilliseconds, double smokeMilliseconds)
    {
        _plumeMs.Add(plumeMilliseconds);
        _smokeMs.Add(smokeMilliseconds);
    }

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
    /// <param name="partState">The gimbal, wheels or pad-idle clamp report (<see cref="PartStateCheck.Report"/>) or the part-animation report (<see cref="AnimationCheck.Report"/>), or null.</param>
    public void WriteReport(
        RenderFrameSnapshot frame, int bodyId, Node3D? bodyNode, Node3D vesselRoot, string? resolvedCraft,
        Camera3D? camera = null, VesselNodes? vessel = null, object? terrain = null, object? site = null, object? partState = null)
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
        // Plan 401: the worst frame of our own work after the warm-up (loading and the first build are in the first frames).
        var worstAfterWarmup = _frameMs.Count > Periapsis.Sim.Diagnostics.FrameProfiler.WarmupFrames ? _frameMs.Skip(Periapsis.Sim.Diagnostics.FrameProfiler.WarmupFrames).Max() : double.NaN;
        var over50 = _frameMs.Skip(Periapsis.Sim.Diagnostics.FrameProfiler.WarmupFrames).Count(x => x > 50.0);
        var p95 = sorted.Count > 0 ? sorted[(int)Math.Min(sorted.Count - 1, Math.Floor(sorted.Count * 0.95))] : double.NaN;

        var asymmetric = _scenario == AsymmetricScenario && camera is not null && vessel is not null
            ? AsymmetricCheck.Measure(frame, camera, vessel, _session)
            : null;

        var contacts = _scenario == ContactsScenario
            ? new Dictionary<string, object?> { ["settled"] = _settle, ["end"] = ContactsReading(), ["rollSteps"] = _rollSteps, ["rollStepsWithTerrainWheel"] = _rollStepsOnTerrain, ["firstTerrainStep"] = _firstTerrainStep, ["lastAllPavingAlongMetres"] = _lastAllPavingMetres, ["runwayLengthMetres"] = RunwayLengthMetres(), ["trace"] = _trace }
            : null;

        var report = new
        {
            scenario = _scenario,
            craft = resolvedCraft ?? _craftLabel,
            simSeconds = Round(_simSeconds),
            frames = _frameMs.Count,
            physicsTickHz = Round(1.0 / _session.PhysicsTickSeconds, 3), // plan 1485: the rate in force at the end
            physicsHighHz = Round(_session.PhysicsHighHz, 3), // plan 1494
            physicsLowHz = Round(_session.PhysicsLowHz, 3),
            physicsRateChanges = _session.PhysicsRateTransitionCount,
            physicsTicksTotal = _session.PhysicsTicksTotal,
            physicsDroppedSeconds = Round(_session.PhysicsClock.DroppedSeconds, 4),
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
            wallFrameMeanMs = _wallMs.Count > 150 ? Round(_wallMs.Skip(150).Average(), 3) : (double?)null,
            wallFrameP95Ms = _wallMs.Count > 150 ? Round(_wallMs.Skip(150).OrderBy(x => x).ElementAt((int)((_wallMs.Count - 150) * 0.95)), 3) : (double?)null,
            drawCalls = _drawCalls,
            renderObjects = _objects,
            treeNodes = _nodes,
            frameTimeMeanMs = Round(mean, 3),
            frameTimeMaxMs = Round(max, 3),
            frameTimeMaxAfterWarmupMs = Round(worstAfterWarmup, 3),
            framesOver50msAfterWarmup = over50,
            frameTimeP95Ms = Round(p95, 3),
            gravityAngleDeg = gravityAngle is { } ga ? Round(ga) : (double?)null,
            gravitySnapshotDown = snapshotDown is { } sd ? new[] { Round(sd.X), Round(sd.Y), Round(sd.Z) } : null,
            gravityNodeDown = nodeDown is { } nd ? new[] { Round(nd.X), Round(nd.Y), Round(nd.Z) } : null,
            gpuRenderMeanMs = _gpuMs.Count > 0 ? Round(_gpuMs.Average(), 3) : (double?)null,
            gpuRenderMaxMs = _gpuMs.Count > 0 ? Round(_gpuMs.Max(), 3) : (double?)null,
            cpuRenderMeanMs = _renderCpuMs.Count > 0 ? Round(_renderCpuMs.Average(), 3) : (double?)null,
            facilityProbeMeanMs = _probeMs.Count > 0 ? Round(_probeMs.Average(), 4) : (double?)null,
            facilityProbeMaxMs = _probeMs.Count > 0 ? Round(_probeMs.Max(), 4) : (double?)null,
            plumesMeanMs = _plumeMs.Count > 0 ? Round(_plumeMs.Average(), 4) : (double?)null,
            plumesMaxMs = _plumeMs.Count > 0 ? Round(_plumeMs.Max(), 4) : (double?)null,
            smokeMeanMs = _smokeMs.Count > 0 ? Round(_smokeMs.Average(), 4) : (double?)null,
            smokeMaxMs = _smokeMs.Count > 0 ? Round(_smokeMs.Max(), 4) : (double?)null,
            profileMsPerFrame = PerfLog.Profiling ? PerfLog.ProfileReport() : null,
            profileHitches = PerfLog.Profiling ? PerfLog.ProfileHitches() : null,
            profilePresses = PerfLog.Profiling ? PerfLog.ProfilePresses() : null,
            workingSetMiB = Round(System.Environment.WorkingSet / 1048576.0, 0),
            backgroundWindow = BackgroundWindow.Report(), // plan 485
            gameDataFolders = Periapsis.Data.Content.ModFolderReport.Last, // plan 624
            managedHeapMiB = Round(GC.GetTotalMemory(false) / 1048576.0, 0),
            jitWarmup = new { methods = JitWarmup.Methods, generics = JitWarmup.GenericMethods, listedTypes = JitWarmup.ListedTypes, ms = Math.Round(JitWarmup.Milliseconds, 0) },
            profileTotalMs = PerfLog.Profiling ? PerfLog.ProfileReportCumulative() : null,
            jitMethods = JitTrace.Snapshot(),
            sunDisc = camera is not null ? SunDiscReading(frame, camera) : null,
            // Plan 1576: what lights the craft (the light's level and ambient the sky set) and what its panels read, with the dominant body the rules took.
            sunLight = new
            {
                dominantBodyId = _session.World.Vessels.Count > DemoFreePlaySession.PrimaryVesselIndex && DemoFreePlaySession.PrimaryVesselIndex >= 0
                    ? _session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel.DominantBodyId : -1,
                lightLevel = Round(AtmosphereNodes.LastSunLevel, 4),
                ambientEnergy = Round(AtmosphereRules.AmbientEnergy(AtmosphereNodes.LastSunLevel), 4),
                ecInShadow = _session.LastEcInShadow,
                ecOccluderBodyId = _session.LastEcOccluderBodyId,
                ecSunShare = Round(_session.LastEcSunShare, 4),
                ecDistanceScale = Round(_session.LastEcDistanceScale, 4),
                ecGenerationPerSecond = Round(_session.LastEcGenerationRate, 4),
            },
            eclipse = BodyNodes.LastEclipse.Where(e => e.Value.Share < 0.9999 || e.Value.Globe || e.Value.Terrain).ToDictionary(e => e.Key.ToString(), e => new { share = Round(e.Value.Share, 5), globe = e.Value.Globe, terrain = e.Value.Terrain }),
            asymmetric,
            terrain,
            site,
            contacts,
            partState,
            launchTrace = _scenario == LaunchScenario ? _launchTrace : null,
            launchSteer = _scenario == LaunchScenario && LaunchSteer.Length == 3 ? LaunchSteer : null,
            pivotTrace = _scenario == LaunchScenario && LaunchSteer.Length == 3 ? _pivotTrace : null,
            // Plan 1618: the structural stress of the run (the worst joint's load over its limit, what broke).
            stress = new
            {
                strength = Round(_session.StructuralStrength, 3),
                peakRatio = Round(_session.StressPeakRatio, 4),
                peakPart = _session.StressPeakPartName,
                breaks = _session.StressBreakCount,
                breakLog = _session.StressBreakLog,
                passes = _session.StressPassCount,
                skips = _session.StressSkipCount,
                threaded = _session.StressThreaded,
            },
        };

        Directory.CreateDirectory(_outDir);
        var json = HarnessJson.Serialize(report, new JsonSerializerOptions { WriteIndented = true, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals });
        File.WriteAllText(OutputPath("json"), json + "\n");
        if (JitTrace.TypeNames() is { } jitTypes)
            File.WriteAllLines(Path.Combine(_outDir, "jit-types.txt"), jitTypes);
        _log($"[Periapsis.Godot] harness {_scenario}: UT {report.utEndWorld} s, altitude {report.altitudeEndMetres} m, "
            + $"vertical {report.verticalSpeedEndMetresPerSecond} m/s, gravity {report.gravityAngleDeg} deg -> {OutputPath("json")}");
        if (asymmetric is not null)
        {
            _log($"[Periapsis.Godot] asymmetric: part {asymmetric.PartName} body X {asymmetric.BodyPosition[0]} m; expected side "
                + $"{asymmetric.ExpectedSide}, rendered side {asymmetric.RenderedSide}, screen x {asymmetric.PartScreenX} vs vessel "
                + $"{asymmetric.VesselScreenX}; agree {asymmetric.Agree}; file side {asymmetric.FileSide}, sim side {asymmetric.SimSideOfCraft}, "
                + $"drawn side {asymmetric.DrawnSideOfCraft}; all agree {asymmetric.AgreeWithFile}");
        }
    }

    private static int PartCount(RenderFrameSnapshot frame) =>
        frame.Vessels.Count > 0 && frame.Vessels[0].Parts is { } parts ? parts.Count : 0;

    /// <summary>Rounds for the report; non-finite values become null (JSON has no NaN).</summary>
    /// <summary>Plan 1141: where the camera sees the star (screen position, whether it is in front of the camera and inside the window), its angular radius and the disc's drawn brightness (0 = not drawn).</summary>
    private static object? SunDiscReading(RenderFrameSnapshot frame, Camera3D camera)
    {
        foreach (var body in frame.Bodies)
        {
            if (body.Id != 1 || body.RadiusMetres <= 0)
                continue;
            var toStar = GodotFrames.Position(body) - camera.GlobalPosition;
            var distance = toStar.Length();
            var behind = camera.IsPositionBehind(camera.GlobalPosition + toStar);
            var at = camera.UnprojectPosition(camera.GlobalPosition + toStar);
            var size = camera.GetViewport().GetVisibleRect().Size;
            return new
            {
                distanceMetres = Round(distance, 0),
                angularRadiusRadians = Round(Math.Asin(Math.Min(1.0, body.RadiusMetres / distance)), 5),
                behindCamera = behind,
                screen = new[] { Round(at.X, 1), Round(at.Y, 1) },
                onScreen = !behind && at.X >= 0 && at.Y >= 0 && at.X <= size.X && at.Y <= size.Y,
                drawnBrightness = Round(AtmosphereNodes.LastSunDiscBrightness, 4),
            };
        }
        return new { missing = "the snapshot has no star body" };
    }

    private static double? Round(double value, int digits = 4) =>
        double.IsFinite(value) ? Math.Round(value, digits, MidpointRounding.AwayFromZero) : null;
}
