// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.GodotHead.Ui;

namespace Periapsis.GodotHead;

/// <summary>
/// The measurements of the harness scenario <c>rail-fit</c> (plan 1797): the flight's tool rail on the pad and then in the map, at the process's <c>--resolution</c>. With
/// <c>-rail-extra N</c> it adds N extra buttons (the way a mod's button is added) first, so a window the stock set fits can overflow. Every button of the rail must lie
/// wholly on the screen, the rail must stay clear of the warp bar under it, and the buttons' height and column count are reported. Screenshots:
/// <c>rail-flight-&lt;w&gt;x&lt;h&gt;.png</c> and <c>rail-map-&lt;w&gt;x&lt;h&gt;.png</c>. Exit 1 when a button is off the screen or the rail runs into the bar.
/// </summary>
public sealed class RailFitCheck
{
    private const double AddAtSeconds = 0.5;
    private const double FlightAtSeconds = 1.5;
    private const double MapAfterSeconds = 3.0;

    private readonly Hud _hud;
    private readonly Map.MapView? _map;
    private readonly int _extra;
    private readonly Action _finish;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();
    private bool _added;
    private int _phase;
    private double _mapAt;

    /// <summary>True when a button is off the screen or the rail overlaps the warp bar (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    public RailFitCheck(Hud hud, Map.MapView? map, int extraButtons, Action finish, Action<string> saveShot, string outDir)
    {
        _hud = hud;
        _map = map;
        _extra = Math.Max(0, extraButtons);
        _finish = finish;
        _saveShot = saveShot;
        _outDir = outDir;
    }

    private static Rect2 RectOf(Control c) => new(c.GlobalPosition, c.Size * c.Scale);

    /// <summary>Adds the extra buttons once the HUD exists.</summary>
    public void DriveBeforeStep(double t)
    {
        if (_added || t < AddAtSeconds - 1e-9)
            return;
        _added = true;
        for (var i = 1; i <= _extra; i++)
            _hud.Rail!.AddExtra("harness-extra-" + i, "Extra " + i, ToolIcons.Get(ToolIcons.Overlays), "Harness extra button " + i);
        _report["extraButtons"] = _extra;
    }

    /// <summary>Measures the pad, then the map, and finishes.</summary>
    public void Sample(double t)
    {
        if (_phase == 0 && t >= FlightAtSeconds - 1e-9)
        {
            _phase = 1;
            var view = _hud.GetViewport().GetVisibleRect().Size;
            Measure("flight", $"rail-flight-{(int)view.X}x{(int)view.Y}.png");
            if (_map is { Active: false })
                _map.Toggle();
            _mapAt = t;
        }
        else if (_phase == 1 && t >= _mapAt + MapAfterSeconds - 1e-9)
        {
            _phase = 2;
            var view = _hud.GetViewport().GetVisibleRect().Size;
            Measure("map", $"rail-map-{(int)view.X}x{(int)view.Y}.png");
            if (_map is { Active: true })
                _map.Toggle();
            _report["failures"] = _failures;
            _finish();
        }
    }

    private void Measure(string label, string shot)
    {
        var view = _hud.GetViewport().GetVisibleRect().Size;
        var rail = _hud.Rail!;
        var railRect = RectOf(rail);
        var warp = _hud.WarpBar!;
        var warpRect = RectOf(warp);
        var railShown = rail.IsVisibleInTree();
        var onScreen = 0;
        var offScreen = new List<string>();
        var buttonRects = new List<string>();
        foreach (var button in rail.Buttons)
        {
            var r = RectOf(button);
            buttonRects.Add($"{button.Name} {Describe(r)}");
            if (r.Position.X >= -0.5f && r.Position.Y >= -0.5f && r.End.X <= view.X + 0.5f && r.End.Y <= view.Y + 0.5f)
                onScreen++;
            else
                offScreen.Add(button.Name);
        }
        var warpShown = warp.IsVisibleInTree() && warpRect.Size.X > 1f && warpRect.Size.Y > 1f;
        var overlapsWarp = railShown && warpShown && railRect.Intersects(warpRect);
        var entry = new Dictionary<string, object?>
        {
            ["viewport"] = new[] { view.X, view.Y },
            ["uiScale"] = UiTheme.Scale,
            ["railShown"] = railShown,
            ["rail"] = Describe(railRect),
            ["warpBar"] = Describe(warpRect),
            ["railOverlapsWarpBar"] = overlapsWarp,
            ["buttons"] = CountOf(rail),
            ["buttonsOnScreen"] = onScreen,
            ["buttonsOffScreen"] = offScreen,
            ["columns"] = rail.ColumnCount,
            ["buttonHeightPx"] = rail.ButtonHeight,
            ["buttonRects"] = buttonRects,
        };
        _report[label] = entry;
        _saveShot(System.IO.Path.Combine(_outDir, shot));
        if (railShown && offScreen.Count > 0)
            Fail($"{label}: {offScreen.Count} button(s) off the screen: {string.Join(", ", offScreen)}");
        if (overlapsWarp)
            Fail($"{label}: the rail {Describe(railRect)} runs into the warp bar {Describe(warpRect)}");
    }

    private static int CountOf(ToolRail rail)
    {
        var n = 0;
        foreach (var _ in rail.Buttons)
            n++;
        return n;
    }

    private static string Describe(Rect2 r) => $"x {r.Position.X:0}..{r.End.X:0}, y {r.Position.Y:0}..{r.End.Y:0}";

    private void Fail(string message)
    {
        Failed = true;
        _failures.Add(message);
        GD.PushError("[Periapsis.Godot] rail-fit: " + message);
    }

    /// <summary>The measurements, for the harness JSON.</summary>
    public object Report() => _report;
}
