// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.GodotHead.Mods;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Presentation.Mods;

namespace Periapsis.Mod.Readouts.Head;

/// <summary>
/// Plan 2029: the <c>readouts</c> harness scenario, the bundled readouts mod's own check (the mod's head adds it, <see cref="ReadoutsHead.Scenarios"/>). Run it on a
/// flight (<c>-harness readouts -site orbit -craft &lt;craft&gt;</c>, background, low quality, <c>--max-fps 30</c>). It checks, every sample after the panel has laid out:
/// <list type="bullet">
/// <item>the altitude box (plan 2082) and the orbit box are in the scene tree and shown (the mod is on);</item>
/// <item>the rows' values equal the texts <see cref="HudText"/> gives for the session's own snapshot at the same time (the numbers did not change with the move): the
/// radar and sea-level altitudes and the situation line, and the orbit's apoapsis, periapsis, thrust-to-weight and total delta-v;</item>
/// <item>and it writes the picture <c>readouts-on.png</c> to the run's folder, for the owner's look at both boxes beside the navball.</item>
/// </list>
/// With the mod switched off (<c>-bundled-disable Readouts</c>) the head is not listed, so this scenario is not available: the off run is asserted by the core's
/// <c>hud-layout</c> check (no flight panel of any mod is drawn, the status panel and the heat line sit where they sit without an altitude box) and its picture.
/// </summary>
public sealed class ReadoutsCheck : IModHarnessCheck
{
    /// <summary>The scenario's name (<c>-harness readouts</c>).</summary>
    public const string Scenario = "readouts";

    /// <summary>How long the scenario runs, in simulated seconds: the box lays out in the first frames, the picture is taken at <see cref="ShotAtSeconds"/>.</summary>
    public const double ScenarioSeconds = 8.0;

    /// <summary>The simulated time the box is first read (after its own deferred placement has run).</summary>
    public const double ReadAtSeconds = 2.0;

    /// <summary>The simulated time the picture is taken.</summary>
    public const double ShotAtSeconds = 4.0;

    /// <summary>The picture's file name in the run's folder.</summary>
    public const string ShotName = "readouts-on.png";

    /// <summary>The host the scenario runs in (its session and its output folder).</summary>
    private readonly IModHarnessHost _host;

    /// <summary>How many reads of the box were made after the first read time.</summary>
    private int _reads;

    /// <summary>How many of those reads showed the snapshot's own texts.</summary>
    private int _matches;

    /// <summary>True when the orbit box was in the scene tree and shown at the last read.</summary>
    private bool _inTree;

    /// <summary>Plan 2082: how many reads of the altitude box showed the snapshot's own texts.</summary>
    private int _altitudeMatches;

    /// <summary>Plan 2082: True when the altitude box was in the scene tree and shown at the last read.</summary>
    private bool _altitudeInTree;

    /// <summary>Plan 2082: the texts the altitude box showed at the last read.</summary>
    private AltitudeReadoutPanel.AltitudeTexts _altitudeShown;

    /// <summary>Plan 2082: the texts the HUD rule gives the snapshot for the altitude box at the last read.</summary>
    private AltitudeReadoutPanel.AltitudeTexts _altitudeExpected;

    /// <summary>True once the picture was taken.</summary>
    private bool _shot;

    /// <summary>The texts the box showed at the last read.</summary>
    private OrbitReadoutPanel.DataTexts _shown;

    /// <summary>The texts the HUD rule gives the snapshot at the last read.</summary>
    private OrbitReadoutPanel.DataTexts _expected;

    /// <summary>True once a read has filled <see cref="_shown"/> and <see cref="_expected"/>.</summary>
    private bool _haveExpected;

    /// <summary>
    /// True when, from <see cref="ReadAtSeconds"/> on, the box was missing or its values differed from the snapshot's texts at the last read, or the check never read
    /// it (the exit code is then 1). False before the first read, which the harness asks each step.
    /// </summary>
    public bool Failed => _started && (_missing || _reads == 0 || !_inTree || !_altitudeInTree || _shown != _expected || _altitudeShown != _altitudeExpected);

    /// <summary>True once the scenario reached the first read time.</summary>
    private bool _started;

    /// <summary>True when the head's panel or the snapshot was missing at the last read.</summary>
    private bool _missing;

    /// <summary>Starts the check on the host's session and output folder.</summary>
    public ReadoutsCheck(IModHarnessHost host)
    {
        // Step 1: keep the host: its session gives the snapshot, its output folder the picture.
        _host = host;
    }

    /// <summary>The check sets no controls: the craft stays as the scenario starts it.</summary>
    public void DriveBeforeStep(double t)
    {
    }

    /// <summary>Reads the box and the snapshot after a step, and takes the picture once.</summary>
    public void Sample(double t, RenderFrameSnapshot frame)
    {
        // Step 1: nothing is read before the box has had its first frames to lay out.
        if (t < ReadAtSeconds)
            return;
        _started = true;
        var panel = ModFlightPanels.Find(OrbitReadoutPanel.PanelKey) as OrbitReadoutPanel;
        var altitude = ModFlightPanels.Find(AltitudeReadoutPanel.PanelKey) as AltitudeReadoutPanel;
        var snapshot = _host.Session.BuildFlightHudSnapshot();
        _inTree = panel is not null && panel.Control.IsInsideTree() && panel.Control.Visible;
        _altitudeInTree = altitude is not null && altitude.Control.IsInsideTree() && altitude.Control.Visible;
        _missing = panel is null || altitude is null || snapshot is null;
        if (panel is null || altitude is null || snapshot is not { } snap)
            return;
        // Step 2: the texts the boxes show, and the texts the HUD rule gives the same snapshot (what the flight drew before the move).
        _shown = panel.Data;
        _expected = new OrbitReadoutPanel.DataTexts(
            HudText.ApoapsisValue(snap),
            HudText.PeriapsisValue(snap),
            HudText.TwrValue(snap),
            HudText.TotalDeltaVValue(snap.CraftTotalDeltaV));
        _altitudeShown = altitude.Texts;
        _altitudeExpected = new AltitudeReadoutPanel.AltitudeTexts(
            HudText.FormatDistance(snap.RadarAltitudeMetres),
            HudText.FormatDistance(snap.SeaLevelAltitudeMetres),
            HudText.SituationLine(snap));
        _haveExpected = true;
        // Step 3: count the reads that agree; the verdict is the last read (a blend of two ticks may differ for one frame).
        _reads++;
        if (_shown == _expected)
            _matches++;
        if (_altitudeShown == _altitudeExpected)
            _altitudeMatches++;
        // Step 4: the picture once, when both boxes are laid out and the craft has been on the pad or in orbit for a while.
        if (!_shot && t >= ShotAtSeconds && _inTree && _altitudeInTree)
        {
            _shot = true;
            _host.SaveShot(System.IO.Path.Combine(_host.OutDirectory, ShotName));
        }
    }

    /// <summary>The scenario's JSON object (written under the harness report).</summary>
    public object Report()
    {
        // Step 1: the two sets of texts, as the box shows them and as the HUD rule gives them (null until the first read).
        object? shown = _haveExpected ? TextsOf(_shown) : null;
        object? expected = _haveExpected ? TextsOf(_expected) : null;
        object? altitudeShown = _haveExpected ? AltitudeTextsOf(_altitudeShown) : null;
        object? altitudeExpected = _haveExpected ? AltitudeTextsOf(_altitudeExpected) : null;
        // Step 2: the verdict and the counts.
        return new
        {
            panelKey = OrbitReadoutPanel.PanelKey,
            panelInTree = _inTree,
            reads = _reads,
            matchingReads = _matches,
            shown,
            expected,
            altitudePanelKey = AltitudeReadoutPanel.PanelKey,
            altitudePanelInTree = _altitudeInTree,
            altitudeMatchingReads = _altitudeMatches,
            altitudeShown,
            altitudeExpected,
            picture = _shot ? ShotName : null,
            failed = Failed,
        };
    }

    /// <summary>The three texts of the altitude box, as JSON fields.</summary>
    private static object AltitudeTextsOf(AltitudeReadoutPanel.AltitudeTexts texts) => new
    {
        radar = texts.Radar,
        sea = texts.Sea,
        situation = texts.Situation,
    };

    /// <summary>The five values of one set of texts, as JSON fields.</summary>
    private static object TextsOf(OrbitReadoutPanel.DataTexts texts) => new
    {
        apoapsis = texts.Apoapsis,
        periapsis = texts.Periapsis,
        twr = texts.Twr,
        totalDeltaV = texts.TotalDeltaV,
    };
}
