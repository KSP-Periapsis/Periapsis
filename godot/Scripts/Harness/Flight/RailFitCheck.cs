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
        // Plan 2015: the mod launcher buttons of the rail against its stock buttons and the window.
        var mods = new List<Button>();
        foreach (var (_, modButton) in rail.ExternalButtons)
            mods.Add(modButton);
        var stock = new List<Button>();
        foreach (var button in rail.Buttons)
            if (!mods.Contains(button))
                stock.Add(button);
        foreach (var failure in RailOverlap.Check(label, mods, stock, new Rect2(Vector2.Zero, view), entry))
            Fail(failure);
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

/// <summary>
/// Plan 2015: the layout check of the mod launcher buttons (the tool rail's external buttons, the hub's and the editor's mod layer) against the stock buttons
/// of the same window: no mod button overlaps another visible button, and each lies wholly inside the window. Used by <see cref="RailFitCheck"/> (the flight rail)
/// and by the editor's mod-scene check (the space centre and the editor).
/// </summary>
public static class RailOverlap
{
    /// <summary>Adds every visible button under <paramref name="node"/> (with an area on the screen) to <paramref name="into"/>.</summary>
    public static void CollectVisible(Node node, List<Button> into)
    {
        if (node is Button button && button.IsVisibleInTree() && button.Size.X > 1f && button.Size.Y > 1f)
            into.Add(button);
        foreach (var child in node.GetChildren())
            CollectVisible(child, into);
    }

    /// <summary>A button's rect on the screen, as the layout places it.</summary>
    public static Rect2 RectOf(Control c) => new(c.GlobalPosition, c.Size * c.Scale);

    /// <summary>
    /// Checks <paramref name="mods"/> against <paramref name="stock"/> and <paramref name="window"/>, writes the rects and the failures under <paramref name="into"/>
    /// (key <c>modLayout</c>) and returns the failures (empty when the layout is clean).
    /// </summary>
    public static List<string> Check(string label, IReadOnlyList<Button> mods, IReadOnlyList<Button> stock, Rect2 window, Dictionary<string, object?> into)
    {
        var failures = new List<string>();
        var rects = new List<string>();
        foreach (var mod in mods)
        {
            var r = RectOf(mod);
            rects.Add($"{mod.Name} {Describe(r)}");
            if (!window.Encloses(r))
                failures.Add($"{label}: {mod.Name} {Describe(r)} is not wholly in the window {Describe(window)}");
            foreach (var other in stock)
            {
                if (ReferenceEquals(other, mod))
                    continue;
                var common = r.Intersection(RectOf(other));
                if (common.HasArea())
                    failures.Add($"{label}: {mod.Name} overlaps {other.Name} ({Describe(common)})");
            }
        }
        into["modLayout"] = new Dictionary<string, object?>
        {
            ["mods"] = rects,
            ["stockButtons"] = stock.Count,
            ["failures"] = failures,
        };
        return failures;
    }

    /// <summary>The rect as the harness prints it (x and y ranges).</summary>
    public static string Describe(Rect2 r) => $"x {r.Position.X:0}..{r.End.X:0}, y {r.Position.Y:0}..{r.End.Y:0}";
}
