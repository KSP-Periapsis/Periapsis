// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using SimVec3 = Periapsis.Sim.Math.Vec3;

namespace Periapsis.GodotHead;

/// <summary>
/// The measurements of the harness scenario <c>navball</c> (plan 266). Run with <c>-site orbit</c>: stability assist holds prograde, then
/// normal; once the vessel has settled on each, the rendered marker node's position (read through the ball camera, not from the pose rule)
/// must be within <see cref="CentreTolerancePixels"/> of the ball centre, and the heading tab must equal the heading of
/// <see cref="NavReference.HeadingPitchRoll"/> computed here from the snapshot's frame-local vessel axes, rounded. Run with <c>-site pad</c>:
/// nose up on the pad, the radial-out marker (the zenith) must be at the centre and the ball's centre pixel must show the colour the colour
/// map has at the painted zenith pole.
/// </summary>
public sealed partial class NavballCheck
{
    public const double CentreTolerancePixels = 2.0;
    /// <summary>Longest a hold is given to settle, in simulated seconds.</summary>
    public const double SettleTimeoutSeconds = 150.0;
    private const double SettledSeconds = 1.0;
    private const double ZenithColourTolerance = 0.2;
    private const double PadMarkerAtSeconds = 1.0;
    private const double PadReadAtSeconds = 1.5;

    private readonly DemoFreePlaySession _session;
    private readonly Hud _hud;
    private readonly string _site;
    private readonly Action _finish;
    private readonly string _outDir;
    private readonly List<Dictionary<string, object?>> _phases = new();
    private readonly (StabilityHoldMode Mode, NavballSymbols.Symbol Marker)[] _holds =
    {
        (StabilityHoldMode.Prograde, NavballSymbols.Symbol.Prograde),
        (StabilityHoldMode.Normal, NavballSymbols.Symbol.Normal),
    };

    private int _phase = -1;
    private double _phaseStart;
    private double _settledFor;
    private bool _padRead;
    private Vector2? _padZenith;
    private Dictionary<string, object?>? _pad;
    private bool _done;

    /// <summary>True when a measured value is outside its tolerance (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    /// <summary>The scenario's own end: the harness stops once this is set.</summary>
    public bool Done => _done;

    /// <param name="finish">Asks the harness to end the scenario at the current time.</param>
    /// <param name="outDir">Where the ball images of each settled hold are written (<c>navball-ball-&lt;hold&gt;.png</c>).</param>
    public NavballCheck(DemoFreePlaySession session, Hud hud, string site, Action finish, string outDir)
    {
        _outDir = outDir;
        _session = session;
        _hud = hud;
        _site = site;
        _finish = finish;
    }

    /// <summary>Drives the session before a step (the hold modes). Orbit site only.</summary>
    public void DriveBeforeStep(double t)
    {
        if (_site != "orbit" || _done || _phase >= 0)
            return;
        StartPhase(0, t);
    }

    private void StartPhase(int index, double t)
    {
        _phase = index;
        _phaseStart = t;
        _settledFor = 0;
        _session.StabilityAssistEnabled = true;
        _session.StabilityHoldMode = _holds[index].Mode;
    }

    /// <summary>Samples after the HUD was refreshed for this step.</summary>
    public void Sample(double t, double dt)
    {
        if (_done || _hud.Navball is not { } navball || _session.BuildFlightHudSnapshot() is not { } snapshot)
            return;
        if (_site == "pad")
        {
            if (_padZenith is null && t >= PadMarkerAtSeconds)
            {
                // The marker is read first, then hidden so the centre pixel is the bare ball.
                _padZenith = navball.MarkerOffsetPixels(NavballSymbols.Symbol.RadialOut) ?? new Vector2(float.NaN, float.NaN);
                navball.SuppressMarkers = true;
            }
            if (!_padRead && t >= PadReadAtSeconds)
            {
                _padRead = true;
                _pad = ReadPad(navball, snapshot);
                navball.SuppressMarkers = false;
                _sasStage = 1;
                _sasAt = t;
                SetPilotExperience(0);
            }
            if (_padRead)
                DriveSasLevels(t, snapshot);
            if (_lookStage >= 0)
                DriveLook(t, navball);
            return;
        }

        if (_phase < 0 || _phase >= _holds.Length)
            return;
        var (mode, marker) = _holds[_phase];
        var offset = navball.MarkerOffsetPixels(marker);
        var within = offset is { } o && o.Length() <= CentreTolerancePixels;
        _settledFor = within ? _settledFor + dt : 0;
        var timedOut = t - _phaseStart >= SettleTimeoutSeconds;
        if (_settledFor < SettledSeconds && !timedOut)
            return;

        var reading = Read(navball, snapshot, mode.ToString(), marker);
        navball.BallImage().SavePng(System.IO.Path.Combine(_outDir, $"navball-ball-{mode}.png"));
        reading["settledSeconds"] = Math.Round(t - _phaseStart, 2);
        reading["timedOut"] = timedOut;
        Failed |= timedOut || reading["pass"] is false;
        _phases.Add(reading);
        if (_phase + 1 < _holds.Length)
            StartPhase(_phase + 1, t);
        else
        {
            _done = true;
            _finish();
        }
    }

    /// <summary>Plan 308: the HUD's orbit, thrust and attitude rows against <see cref="HudText"/> over the same snapshot; the drawn texts and the expected ones go in the report.</summary>
    private (bool Ok, Dictionary<string, object?> Report) CheckData(FlightHudSnapshot snapshot)
    {
        // Plan 2029: the orbit box is the readouts mod's panel; with the mod on it is found, and the mod's own check (readouts) covers the rest.
        var drawn = (Periapsis.GodotHead.Mods.ModFlightPanels.Find(Periapsis.Mod.Readouts.Head.OrbitReadoutPanel.PanelKey) as Periapsis.Mod.Readouts.Head.OrbitReadoutPanel)?.Data ?? default;
        var expected = new Periapsis.Mod.Readouts.Head.OrbitReadoutPanel.DataTexts(
            HudText.ApoapsisValue(snapshot), HudText.PeriapsisValue(snapshot), HudText.TwrValue(snapshot), HudText.TotalDeltaVValue(snapshot.CraftTotalDeltaV));
        // Plan 327: a marker's whole icon stays inside the ball's rim at every angle from the view axis (0 to 89 degrees), and shrinks toward the rim.
        var half = UiTheme.MarkerSize * 0.5f;
        var rimOk = true;
        var rimSamples = new List<double[]>();
        var lastScale = 2.0;
        for (var degrees = 0; degrees <= 89; degrees += 1)
        {
            var angle = degrees * Math.PI / 180.0;
            var (position, scale) = NavballView.FitToDisc(new Sim.Math.Vec3(Math.Sin(angle), 0.0, Math.Cos(angle)));
            var edge = Math.Sqrt(position.X * position.X + position.Y * position.Y) + scale * half;
            rimOk &= edge <= 1.0001 && scale <= lastScale + 1e-6 && (degrees != 0 || scale > 0.999);
            lastScale = scale;
            if (degrees % 15 == 0 || degrees == 89)
                rimSamples.Add(new[] { degrees, scale, edge });
        }
        // Plan 647: the rim arrow of a marker on the back points along its sideways part (screen +y down); none on the face.
        // The angle is compared as a direction: straight left is pi or -pi (Atan2 of a negative zero), the same arrow.
        static bool Near(float? a, double b) => a is { } v && Math.Abs(Math.Cos(v) - Math.Cos(b)) < 1e-4 && Math.Abs(Math.Sin(v) - Math.Sin(b)) < 1e-4;
        var arrowOk = NavballView.RimArrowAngle(new Sim.Math.Vec3(0, 0, 1)) is null
            && NavballView.RimArrowAngle(new Sim.Math.Vec3(0.1, 0, 0.01)) is null
            && Near(NavballView.RimArrowAngle(new Sim.Math.Vec3(0.5, 0, -0.866)), 0.0)
            && Near(NavballView.RimArrowAngle(new Sim.Math.Vec3(-0.5, 0, -0.866)), Math.PI)
            && Near(NavballView.RimArrowAngle(new Sim.Math.Vec3(0, 0.5, -0.866)), -Math.PI / 2)
            && Near(NavballView.RimArrowAngle(new Sim.Math.Vec3(0, -0.5, -0.866)), Math.PI / 2)
            && Near(NavballView.RimArrowAngle(new Sim.Math.Vec3(0, 0, -1)), -Math.PI / 2);
        rimOk &= arrowOk;
        var ok = drawn == expected && rimOk;
        return (ok, new Dictionary<string, object?>
        {
            ["rimFitOk"] = rimOk, ["rimSamples(deg,scale,edge)"] = rimSamples,
            ["apoapsis"] = drawn.Apoapsis, ["periapsis"] = drawn.Periapsis, ["twr"] = drawn.Twr,["totalDeltaV"] = drawn.TotalDeltaV,
            ["snapshotApoapsisMetres"] = snapshot.ApoapsisAltitudeMetres, ["snapshotPeriapsisMetres"] = snapshot.PeriapsisAltitudeMetres, ["snapshotEscaping"] = snapshot.Escaping,
            ["snapshotTwr"] = snapshot.ThrustToWeightRatio, ["snapshotPitch"] = snapshot.PitchDegrees, ["snapshotRoll"] = snapshot.RollDegrees, ["match"] = ok,
        });
    }

    private Dictionary<string, object?> Read(NavballView navball, FlightHudSnapshot snapshot, string hold, NavballSymbols.Symbol marker)
    {
        var offset = navball.MarkerOffsetPixels(marker);
        var offsetLength = offset?.Length() ?? double.NaN;
        var (expectedHeading, underReticleHeading) = ExpectedHeading(snapshot);
        var tabText = navball.HeadingText;
        var expectedText = (((int)Math.Round(expectedHeading, MidpointRounding.AwayFromZero)) % 360).ToString("000", CultureInfo.InvariantCulture) + "°";
        var markerOk = offset is not null && offsetLength <= CentreTolerancePixels;
        var headingOk = tabText == expectedText;
        var opposite = marker == NavballSymbols.Symbol.Prograde ? NavballSymbols.Symbol.Retrograde : NavballSymbols.Symbol.AntiNormal;
        var oppositeHidden = navball.MarkerOffsetPixels(opposite) is null;
        var (dataOk, dataReport) = CheckData(snapshot);
        // Plan 831: the held marker's hover text is its name (with the speed frame), and every symbol has a named hold button and a marker name.
        var markerTip = offset is { } po ? navball.MarkerTooltipAt(navball.BallCentre + po) : "";
        var expectedTip = HudText.NavMarkerName(NavballSymbols.TitleOf(marker), snapshot.EffectiveViewMode);
        var allNamed = Enum.GetValues<NavballSymbols.Symbol>().All(s => HudText.NavMarkerName(NavballSymbols.TitleOf(s), snapshot.EffectiveViewMode).Length > 0)
            && _hud.Readouts!.HoldButton(StabilityHoldMode.Target).TooltipText == "hold Target"
            && _hud.Readouts!.HoldButton(marker == NavballSymbols.Symbol.Prograde ? StabilityHoldMode.Prograde : StabilityHoldMode.Normal).TooltipText == "hold " + expectedTip;
        var tipOk = markerTip == expectedTip && allNamed;
        return new Dictionary<string, object?>
        {
            ["markerTooltip"] = markerTip,
            ["markerTooltipExpected"] = expectedTip,
            ["tooltipsOk"] = tipOk,
            ["data"] = dataReport,
            ["hold"] = hold,
            ["marker"] = marker.ToString(),
            ["markerOffsetPixels"] = offset is { } v ? new[] { Math.Round(v.X, 3), Math.Round(v.Y, 3) } : null,
            ["markerOffsetLengthPixels"] = Math.Round(offsetLength, 3),
            ["tolerancePixels"] = CentreTolerancePixels,
            ["headingTab"] = tabText,
            ["headingExpectedRounded"] = expectedText,
            ["headingFromHeadingPitchRoll"] = Math.Round(expectedHeading, 3),
            ["headingSnapshot"] = Math.Round(snapshot.HeadingDegrees, 3),
            ["headingUnderReticleFromPose"] = Math.Round(underReticleHeading, 3),
            ["oppositeMarkerHidden"] = oppositeHidden,
            ["pitchDegrees"] = Math.Round(snapshot.PitchDegrees, 3),
            ["ballRadiusPixels"] = Math.Round(navball.BallRadiusPixels, 1),
            ["pass"] = markerOk && headingOk && oppositeHidden && dataOk && tipOk,
        };
    }

    /// <summary>The heading from <see cref="NavReference.HeadingPitchRoll"/> over the snapshot's frame-local axes, and the pose's heading under the reticle.</summary>
    private static (double FromHeadingPitchRoll, double UnderReticle) ExpectedHeading(FlightHudSnapshot snapshot)
    {
        var f = snapshot.VesselForwardInFrame.Normalized;
        var u = snapshot.VesselUpInFrame.Normalized;
        // The frame-local numbers are a left-handed triple (right, up, forward), so a cross product comes out mirrored: the body +X is Cross(f, u) here (plan 330).
        var right = SimVec3.Cross(f, u).Normalized;
        var angles = NavReference.HeadingPitchRoll(f, right, u, new SimVec3(0, 0, 1), new SimVec3(1, 0, 0), new SimVec3(0, 1, 0));
        var under = NavballPose.TryOrientation(f, u, out var o) ? NavballPose.HeadingOf(NavballPose.DirectionUnderReticle(o)) : double.NaN;
        return (angles.HeadingDegrees, under);
    }

    private Dictionary<string, object?> ReadPad(NavballView navball, FlightHudSnapshot snapshot)
    {
        Vector2? zenith = _padZenith is { } z && double.IsFinite(z.X) ? z : null;
        var zenithLength = zenith?.Length() ?? double.NaN;
        var colours = navball.PoleColours();
        double zenithDistance = double.NaN, nadirDistance = double.NaN;
        object? zenithColour = null, nadirColour = null, rendered = null;
        if (colours is { } c)
        {
            zenithDistance = Distance(c.Zenith, c.Rendered);
            nadirDistance = Distance(c.Nadir, c.Rendered);
            zenithColour = Rgb(c.Zenith);
            nadirColour = Rgb(c.Nadir);
            rendered = Rgb(c.Rendered);
        }
        var markerOk = zenith is not null && zenithLength <= CentreTolerancePixels;
        var colourOk = colours is not null && zenithDistance <= ZenithColourTolerance && zenithDistance < nadirDistance;
        var (expectedHeading, _) = ExpectedHeading(snapshot);
        var expectedText = (((int)Math.Round(expectedHeading, MidpointRounding.AwayFromZero)) % 360).ToString("000", CultureInfo.InvariantCulture) + "°";
        var headingOk = navball.HeadingText == expectedText;
        var (padDataOk, padDataReport) = CheckData(snapshot);
        Failed |= !(markerOk && colourOk && headingOk && padDataOk);
        return new Dictionary<string, object?>
        {
            ["data"] = padDataReport,
            ["pitchDegrees"] = Math.Round(snapshot.PitchDegrees, 3),
            ["zenithMarkerOffsetPixels"] = zenith is { } v ? new[] { Math.Round(v.X, 3), Math.Round(v.Y, 3) } : null,
            ["zenithMarkerOffsetLengthPixels"] = Math.Round(zenithLength, 3),
            ["tolerancePixels"] = CentreTolerancePixels,
            ["albedoNearZenithPole"] = zenithColour,
            ["albedoNearOppositePole"] = nadirColour,
            ["renderedCentreColour"] = rendered,
            ["distanceToZenithPole"] = Math.Round(zenithDistance, 4),
            ["distanceToOppositePole"] = Math.Round(nadirDistance, 4),
            ["colourTolerance"] = ZenithColourTolerance,
            ["headingTab"] = navball.HeadingText,
            ["headingExpectedRounded"] = expectedText,
            ["pass"] = markerOk && colourOk && headingOk && padDataOk,
        };
    }

    private static double Distance(Color a, Color b) =>
        Math.Sqrt(Math.Pow(a.R - b.R, 2) + Math.Pow(a.G - b.G, 2) + Math.Pow(a.B - b.B, 2));

    private static double[] Rgb(Color c) => new[] { Math.Round(c.R, 3), Math.Round(c.G, 3), Math.Round(c.B, 3) };

    private int _sasStage;
    private double _sasAt;
    private readonly Dictionary<string, object?> _sasLevels = new();
    private static readonly StabilityHoldMode[] SasProbe =
    {
        StabilityHoldMode.Current, StabilityHoldMode.Prograde, StabilityHoldMode.Retrograde, StabilityHoldMode.Normal,
        StabilityHoldMode.RadialIn, StabilityHoldMode.Target, StabilityHoldMode.Manoeuvre,
    };

    /// <summary>Plan 1457: the pod's pilot is made a career pilot with the points of level <paramref name="level"/> (0 or 3), and the session reads it again.</summary>
    private void SetPilotExperience(int level)
    {
        _session.GameMode = "Career";
        var difficulty = Sim.Career.DifficultyPresets.ForMode("Career");
        difficulty.EnableKerbalExperience = true;
        _session.Difficulty = difficulty;
        var name = _session.PrimaryCrew.Values.SelectMany(n => n).First();
        _session.World.Roster.Update(name, m => m.WithPair("extraXP", level == 0 ? "0" : "16"));
        _session.World.SetCrew(0, new Dictionary<string, IReadOnlyList<string>>(_session.World.Vessels[0].Crew!));
    }

    /// <summary>Plan 1457: the hold buttons at pilot level 0 and 3 (states from <see cref="HudText.HoldButton"/>, a picture of each); stage 1 reads level 0, stage 2 level 3.</summary>
    private void DriveSasLevels(double t, FlightHudSnapshot snapshot)
    {
        if (_sasStage is 0 or 3 || t - _sasAt < 0.5)
            return;
        var level = _sasStage == 1 ? 0 : 3;
        var states = SasProbe.ToDictionary(m => m.ToString(), m => HudText.HoldButton(m, snapshot).ToString());
        var accepted = SasProbe.Where(m => _session.HoldModeAllowed(m)).Select(m => m.ToString()).ToArray();
        _hud.GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(_outDir, $"navball-sas-level{level}.png"));
        _sasLevels[$"level{level}"] = new Dictionary<string, object?> { ["serviceLevel"] = snapshot.SasServiceLevel, ["buttons"] = states, ["allowed"] = accepted };
        var prograde = states[nameof(StabilityHoldMode.Prograde)];
        var normal = states[nameof(StabilityHoldMode.Normal)];
        Failed |= level == 0
            ? snapshot.SasServiceLevel != 0 || prograde != "Unavailable" || normal != "Unavailable" || states[nameof(StabilityHoldMode.Current)] == "Unavailable"
            : snapshot.SasServiceLevel != 3 || prograde == "Unavailable" || normal == "Unavailable";
        if (_sasStage == 1)
        {
            _sasStage = 2;
            _sasAt = t;
            SetPilotExperience(3);
            return;
        }
        _sasStage = 3;
        if (LookEnabled)
        {
            _lookStage = 0;
            _lookAt = t;
            return;
        }
        _done = true;
        _finish();
    }

    /// <summary>The report object for the JSON.</summary>
    public object Report() => new
    {
        site = _site,
        accentHex = UiTheme.Accent.ToHtml(false),
        uiScale = UiTheme.Scale,
        failed = Failed,
        phases = _phases,
        pad = _pad,
        sasLevels = _sasLevels,
        look = _look,
    };
}
