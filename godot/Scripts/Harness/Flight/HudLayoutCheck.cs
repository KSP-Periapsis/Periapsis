// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The measurements of the harness scenario <c>hud-layout</c> (plan 321), run on the pad at whatever resolution (<c>--resolution</c>) and UI scale (<c>-ui-scale</c>) the process was
/// given: every always-visible HUD panel's rectangle against the clear centre of the screen (<see cref="UiTheme.CentreClearRegion"/>, the central 30 % of the width by 40 % of the height).
/// None may intersect it. Two panels are held to a stricter rule, the whole central column of the screen whatever their height: the altitude box ends left of the region, the orbit / thrust / attitude box
/// starts right of it. The navball is the one instrument allowed in the region (a bottom-anchored 282 px instrument is 43 % of a 648 px screen); it is held to sit left of the screen centre by the
/// theme's shift and to leave the centre point itself clear. The warp bar's width is held to <see cref="UiTheme.WarpBarMaxWidth"/>. The on-demand panels (resources, crew...) are measured
/// with the resources panel open and reported, not held to the rule. A panel off the screen is reported too (the layout does not shrink below the screen size).
/// </summary>
public sealed class HudLayoutCheck
{
    private const double CheckAtSeconds = 1.0;
    private const float Epsilon = 0.5f;

    private readonly Hud _hud;
    private readonly Action _finish;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private readonly List<Dictionary<string, object?>> _panels = new();
    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();
    private bool _done;
    private bool _opened;

    /// <summary>True when a measured value is outside its rule (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    public HudLayoutCheck(Hud hud, Action finish, Action<string> saveShot, string outDir)
    {
        _hud = hud;
        _finish = finish;
        _saveShot = saveShot;
        _outDir = outDir;
    }

    /// <summary>Opens the resources panel shortly before the measurement so the on-demand reading has something to read.</summary>
    public void DriveBeforeStep(double t)
    {
        if (!_opened && t >= CheckAtSeconds - 0.5)
        {
            _opened = true;
            _hud.ToggleResources();
        }
    }

    private static Rect2 RectOf(Control c) => new(c.GlobalPosition, c.Size * c.Scale);

    /// <summary>Measures once, after the HUD was refreshed for this step.</summary>
    public void Sample(double t)
    {
        if (_done || t < CheckAtSeconds - 1e-9)
            return;
        _done = true;
        var view = _hud.GetViewport().GetVisibleRect().Size;
        var centre = UiTheme.CentreClearRegion(view);
        _report["viewport"] = new[] { view.X, view.Y };
        _report["uiScale"] = UiTheme.Scale;
        _report["centreRegion"] = Describe(centre);
        var readouts = _hud.Readouts!;
        var always = new List<(string Name, Control Panel)>
        {
            ("status", readouts.StatusPanel), ("holdButtons", readouts.HoldPanel),
            ("stageStack", _hud.Stack!), ("warpBar", _hud.WarpBar!), ("toolRail", _hud.Rail!), ("heat", _hud.Heat!),
        };
        // Plan 2082: the altitude box is the readouts mod's left-column panel; it is checked only when the mod shows it.
        if (Periapsis.GodotHead.Mods.ModFlightPanels.LeftOfCentreControl() is { } altitudeBox)
            always.Insert(1, ("altitude", altitudeBox));
        // Plan 2029: the data box is the readouts mod's flight panel; it is checked only when the mod shows it.
        if (Periapsis.GodotHead.Mods.ModFlightPanels.RightOfCentreControl() is { } dataBox)
            always.Insert(2, ("data", dataBox));
        foreach (var (name, panel) in always)
        {
            var rect = RectOf(panel);
            // A hidden panel is not on screen; the heat line is hidden while nothing is hot.
            var shown = panel.IsVisibleInTree() && rect.Size.X > 1f && rect.Size.Y > 1f;
            var intersects = shown && rect.Intersects(centre);
            var entry = Entry(name, rect, shown, view);
            entry["intersectsCentre"] = intersects;
            if (intersects)
                Fail($"{name} {Describe(rect)} intersects the clear centre {Describe(centre)}");
            _panels.Add(entry);
        }

        // Panels on top of one another: a split box on any other panel fails the run; the rest is reported (a tall stage stack on a short screen runs over the warp bar, as it always did).
        var supported = view.X / UiTheme.Scale >= UiTheme.HudMinLogicalWidth - 0.5f && view.Y / UiTheme.Scale >= UiTheme.HudMinLogicalHeight - 0.5f;
        _report["supportedSize"] = supported;
        var overlaps = new List<string>();
        for (var i = 0; i < always.Count; i++)
        {
            for (var j = i + 1; j < always.Count; j++)
            {
                var (nameA, a) = always[i];
                var (nameB, b) = always[j];
                if (!a.IsVisibleInTree() || !b.IsVisibleInTree() || a.Size.X < 1f || b.Size.X < 1f || !RectOf(a).Intersects(RectOf(b)))
                    continue;
                overlaps.Add(nameA + " / " + nameB);
                if (supported && (nameA is "altitude" or "data" or "flightMenu" || nameB is "altitude" or "data" or "flightMenu"))
                    Fail($"{nameA} {Describe(RectOf(a))} overlaps {nameB} {Describe(RectOf(b))}");
            }
        }
        _report["panelOverlaps"] = overlaps;

        // The two split boxes: the whole central column stays clear of them, at any height.
        // Plan 2082: with the mod switched off there is no altitude box, so there is nothing to keep left of the column.
        var altitudeControl = Periapsis.GodotHead.Mods.ModFlightPanels.LeftOfCentreControl();
        var altitude = altitudeControl is null ? new Rect2(centre.Position.X, 0, 0, 0) : RectOf(altitudeControl);
        // Plan 2029: the data box is the readouts mod's; with the mod switched off there is no box, so there is nothing to keep right of the column.
        var dataControl = Periapsis.GodotHead.Mods.ModFlightPanels.RightOfCentreControl();
        var data = dataControl is null ? new Rect2(centre.End.X, 0, 0, 0) : RectOf(dataControl);
        var altitudeLeftOk = altitude.End.X <= centre.Position.X + Epsilon;
        var dataRightOk = data.Position.X >= centre.End.X - Epsilon;
        _report["altitudeLeftOfCentreColumn"] = altitudeLeftOk;
        _report["dataRightOfCentreColumn"] = dataRightOk;
        if (!altitudeLeftOk)
            Fail($"the altitude box {Describe(altitude)} is not left of the centre column");
        if (!dataRightOk)
            Fail($"the data box {Describe(data)} is not right of the centre column");
        // Plan 2082: with the bundled readouts mod switched off (-bundled-disable Readouts) no flight panel is drawn at all: the altitude box and the orbit box are both gone.
        if (Periapsis.Data.Mods.ModPlugins.DisabledBundled.Contains("Readouts"))
        {
            var noPanels = Periapsis.GodotHead.Mods.ModFlightPanels.All.Count == 0
                && Periapsis.GodotHead.Mods.ModFlightPanels.LeftOfCentreControl() is null
                && Periapsis.GodotHead.Mods.ModFlightPanels.RightOfCentreControl() is null;
            _report["readoutsOff"] = noPanels;
            if (!noPanels)
                Fail("the readouts mod is switched off, but a flight panel is still drawn (the altitude or orbit box)");
        }

        // The navball: left of the screen centre by the theme's shift, the centre point clear, bottom-anchored on the screen.
        var navball = _hud.Navball!;
        var navCentre = navball.GlobalPosition + navball.ScaledBallCentre;
        // Left of the centre by the shift; on a screen too small for that the whole instrument is kept on the screen instead.
        var unclamped = view.X * 0.5 - UiTheme.Px(UiTheme.NavballShiftLeft);
        var clamped = unclamped < navball.ScaledBallCentre.X;
        var expectedX = Math.Max(unclamped, navball.ScaledBallCentre.X);
        // Plan 436: a player-set position (settings or PERIAPSIS_NAVBALL_PREFS) puts the footprint where the shared rule says; the left-of-centre rule is plan 321's default place only.
        var prefs = _hud.NavballPrefs?.Invoke();
        var custom = prefs is { X: not null };
        if (custom)
            expectedX = NavballRules.Left(view.X, navball.FootprintSize.X, prefs!.Value.X, UiTheme.Px(UiTheme.NavballShiftLeft)) + navball.ScaledBallCentre.X;
        var navOk = Math.Abs(navCentre.X - expectedX) < 1.5f && (custom || navCentre.X < view.X * 0.5f);
        var discClear = navCentre.DistanceTo(view * 0.5f) > navball.ScaledOuterRadius;
        var navRect = RectOf(navball);
        var anchored = navRect.End.Y <= view.Y + Epsilon;
        _report["navball"] = new Dictionary<string, object?>
        {
            ["rect"] = Describe(navRect), ["ballCentre"] = new[] { navCentre.X, navCentre.Y }, ["expectedCentreX"] = expectedX,
            ["leftOfScreenCentre"] = navOk, ["screenCentrePointClear"] = discClear, ["insideBottomEdge"] = anchored,
            ["clampedToScreenEdge"] = clamped,
            ["rectIntersectsCentreRegion(informational)"] = navRect.Intersects(centre),
        };
        if (!navOk)
            Fail($"the navball centre x {navCentre.X:F1} is not {expectedX:F1} (left of the screen centre)");
        // A navball wider than the room left of the centre (clamped to the screen edge) cannot keep the centre point clear: the screen is too small for this UI scale, and the run reports it.
        if (!discClear && !clamped && !custom)
            Fail("the navball's disc covers the screen centre point");
        if (!anchored)
            Fail("the navball runs past the bottom edge");

        // The warp bar's size limit.
        var warp = _hud.WarpBar!;
        var widthOk = warp.Size.X <= UiTheme.Px(UiTheme.WarpBarMaxWidth) + Epsilon;
        _report["warpBar"] = new Dictionary<string, object?> { ["widthPx"] = warp.Size.X, ["limitPx"] = UiTheme.Px(UiTheme.WarpBarMaxWidth), ["pass"] = widthOk, ["label"] = warp.StateText };
        if (!widthOk)
            Fail($"the warp bar is {warp.Size.X:F1} px wide, over {UiTheme.Px(UiTheme.WarpBarMaxWidth):F1}");

        // On demand: the resources panel open.
        var onDemand = new List<Dictionary<string, object?>>();
        if (_hud.Resources is { Visible: true } resources)
        {
            var rect = RectOf(resources);
            var entry = Entry("resources(open)", rect, true, view);
            entry["intersectsCentre"] = rect.Intersects(centre);
            onDemand.Add(entry);
        }
        _report["onDemand(informational)"] = onDemand;
        _report["panels"] = _panels;
        var scale = UiTheme.Scale.ToString("0.0", CultureInfo.InvariantCulture);
        _saveShot(System.IO.Path.Combine(_outDir, $"hud-layout-{(int)view.X}x{(int)view.Y}-s{scale}.png"));
        _finish();
    }

    private static Dictionary<string, object?> Entry(string name, Rect2 rect, bool shown, Vector2 view) => new()
    {
        ["name"] = name, ["rect"] = Describe(rect), ["shown"] = shown,
        ["insideViewport(informational)"] = rect.Position.X >= -Epsilon && rect.Position.Y >= -Epsilon && rect.End.X <= view.X + Epsilon && rect.End.Y <= view.Y + Epsilon,
    };

    private static string Describe(Rect2 r) =>
        string.Format(CultureInfo.InvariantCulture, "x {0:F0}..{1:F0}, y {2:F0}..{3:F0}", r.Position.X, r.End.X, r.Position.Y, r.End.Y);

    private void Fail(string what)
    {
        Failed = true;
        _failures.Add(what);
        GD.Print("[Periapsis.Godot] hud-layout check FAILED: " + what);
    }

    /// <summary>The report object for the JSON.</summary>
    public object Report()
    {
        _report["failures"] = _failures;
        _report["note"] = _report.TryGetValue("navball", out var nav) && nav is Dictionary<string, object?> n && n.TryGetValue("clampedToScreenEdge", out var c) && c is true
            ? "navball clamped to the screen edge: this UI scale is too large for this screen to keep the centre point clear of the disc"
            : "";
        _report["pass"] = !Failed && _done;
        if (!_done)
            Failed = true;
        return _report;
    }
}
