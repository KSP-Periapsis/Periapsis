// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.IO;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>rail-placement</c> scenario (plan 2068): the mod launcher row of the editor (the bottom, to the right of the symmetry bar and left of the staging
/// column) in the assembly building and the hangar, empty and with a craft, and the row of the tracking station (the top, between its list and its right-hand
/// column). Each row must not overlap any visible panel of its scene (the staging column, the parts list, the symmetry bar, the tool row, the station's panels),
/// every button must lie on the screen, and one press of the first button must reach its mod (its on state or its windows change). Run with the native mod layer
/// (<c>PERIAPSIS_MODHOST_NATIVE=1</c>, the standard <c>PERIAPSIS_MODHOST_NATIVE_MODS</c>) at several <c>--resolution</c>s. Arguments as for <c>editor</c>.
/// Writes <c>harness-rail-placement.json</c> and <c>rail-*-&lt;w&gt;x&lt;h&gt;.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The mod row placement scenario (plan 2068, <c>EditorCheck.RailPlacement.cs</c>).</summary>
    public const string RailPlacementScenario = "rail-placement";

    private bool _railPlacementMode;
    private bool? _pressOn0;
    private int _pressWindows0;

    private ToolRail? EditorModRail() => Flight?.ModSceneEditor?.Rail;

    private ToolRail? StationModRail() => Flight?.ModSceneStation?.Rail;

    private void AddRailPlacementScript()
    {
        OpenAndWait(CraftFacility.Vab);
        Add(() => _stepSeconds > 0.8);
        Do(() => RailPlacementCheck("editor-vab-empty", EditorModRail()));
        Do(() => Check(Editor.LoadFile(Path.Combine(_installPath, "Ships", "VAB", "Kerbal X.craft")), "Kerbal X must load"));
        Add(() => _stepSeconds > 0.8);
        Do(() => RailPlacementCheck("editor-vab-craft", EditorModRail()));
        Do(() => RailPressStart("editor-vab", EditorModRail()));
        Wait(1.0);
        Do(() => RailPressEnd("editor-vab", EditorModRail()));
        OpenAndWait(CraftFacility.Sph);
        Add(() => _stepSeconds > 0.8);
        Do(() => RailPlacementCheck("editor-sph-empty", EditorModRail()));
        Do(() => Check(Editor.LoadFile(Path.Combine(_installPath, "Ships", "SPH", "Aeris 4A.craft")), "Aeris 4A must load"));
        Add(() => _stepSeconds > 0.8);
        Do(() => RailPlacementCheck("editor-sph-craft", EditorModRail()));
        Do(() => Flight!.CloseEditor());
        Add(() => Flight is { HubActive: true } && _stepSeconds > 0.5);
        Wait(1.0);
        Do(() => Flight!.EnterTrackingStation());
        Add(() => Flight is { TrackingActive: true } && _stepSeconds > 0.5);
        Wait(2.5);
        Do(() => RailPlacementCheck("station", StationModRail()));
        Do(() => RailPressStart("station", StationModRail()));
        Wait(1.0);
        Do(() => RailPressEnd("station", StationModRail()));
    }

    /// <summary>Measures a mod row against the panels of its scene and the screen, and writes a picture of it.</summary>
    private void RailPlacementCheck(string tag, ToolRail? rail)
    {
        var view = GetViewport().GetVisibleRect().Size;
        var size = $"{(int)view.X}x{(int)view.Y}";
        var entry = new Dictionary<string, object?> { ["viewport"] = size };
        _report["railPlacement-" + tag] = entry;
        if (rail is null || !rail.IsVisibleInTree())
        {
            Fail($"{tag}: the mod row is not shown");
            return;
        }
        var railRect = rail.GetGlobalRect();
        var buttons = rail.ExternalButtons;
        var onScreen = 0;
        var offScreen = new List<string>();
        foreach (var (model, button) in buttons)
        {
            var r = button.GetGlobalRect();
            if (r.Position.X >= -0.5f && r.Position.Y >= -0.5f && r.End.X <= view.X + 0.5f && r.End.Y <= view.Y + 0.5f)
                onScreen++;
            else
                offScreen.Add(model.Key);
        }
        var panels = new List<Control>();
        CollectRailPanels(GetTree().Root, panels);
        var overlaps = new List<string>();
        foreach (var panel in panels)
        {
            if (panel.IsAncestorOf(rail) || rail.IsAncestorOf(panel))
                continue;
            var common = railRect.Intersection(panel.GetGlobalRect());
            if (common.Size.X > 1f && common.Size.Y > 1f)
                overlaps.Add($"{PanelPath(panel)} {RailOverlap.Describe(common)}");
        }
        entry["row"] = RailOverlap.Describe(railRect);
        entry["rowBox"] = new[] { railRect.Position.X, railRect.Position.Y, railRect.Size.X, railRect.Size.Y };
        entry["buttons"] = buttons.Count;
        entry["buttonsOnScreen"] = onScreen;
        entry["buttonsOffScreen"] = offScreen;
        entry["rows"] = rail.ColumnCount;
        entry["buttonHeightPx"] = rail.ButtonHeight;
        entry["panelsChecked"] = panels.Count;
        entry["overlaps"] = overlaps;
        Shot($"rail-{tag}-{size}.png");
        Check(buttons.Count > 0, $"{tag}: the mod row holds its buttons: {buttons.Count}");
        Check(overlaps.Count == 0, $"{tag}: the mod row ({RailOverlap.Describe(railRect)}) overlaps a panel: " + string.Join("; ", overlaps));
        Check(offScreen.Count == 0, $"{tag}: mod row buttons off the screen: " + string.Join(", ", offScreen));
    }

    /// <summary>
    /// The visible panels under the tree (the rail's own pill excluded by the caller): the kit's panels (<see cref="PanelContainer"/>) and the plain
    /// <see cref="Panel"/> nodes a stock window is drawn on (the editor's static analysis dock is one).
    /// </summary>
    private static void CollectRailPanels(Node node, List<Control> into)
    {
        if (node is Control { Visible: true } panel and (PanelContainer or Panel) && panel.IsVisibleInTree() && panel.Size.X > 4f && panel.Size.Y > 4f)
            into.Add(panel);
        foreach (var child in node.GetChildren())
            CollectRailPanels(child, into);
    }

    /// <summary>The panel's place in the tree and the text of its first label or button (what the panel is), for the report.</summary>
    private static string PanelPath(Control panel)
    {
        var path = panel.GetPath().ToString();
        path = path.Length > 90 ? "..." + path[^90..] : path;
        var text = FirstText(panel, 0);
        return text is null ? path : $"{path} [{text}]";
    }

    private static string? FirstText(Node node, int depth)
    {
        if (depth > 6)
            return null;
        if (node is Label { Visible: true } label && label.Text.Length > 0)
            return label.Text;
        if (node is Button { Visible: true } button && button.Text.Length > 0)
            return button.Text;
        foreach (var child in node.GetChildren())
            if (FirstText(child, depth + 1) is { } found)
                return found;
        return null;
    }

    private void RailPressStart(string tag, ToolRail? rail)
    {
        var provider = ExternalModules.Provider;
        if (rail is null || rail.ExternalButtons.Count == 0 || provider is null)
        {
            Fail($"{tag}: no mod button to press");
            return;
        }
        var (model, button) = rail.ExternalButtons[0];
        _pressOn0 = OnState(provider, model.Key);
        _pressWindows0 = ScreenWindows(provider);
        button.EmitSignal(BaseButton.SignalName.Pressed);
        _report["railPress-" + tag] = new Dictionary<string, object?> { ["button"] = model.Owner, ["on"] = _pressOn0, ["windows"] = _pressWindows0 };
    }

    private void RailPressEnd(string tag, ToolRail? rail)
    {
        var provider = ExternalModules.Provider;
        if (rail is null || rail.ExternalButtons.Count == 0 || provider is null)
            return;
        var key = rail.ExternalButtons[0].Model.Key;
        var on = OnState(provider, key);
        var windows = ScreenWindows(provider);
        var reached = on != _pressOn0 || windows != _pressWindows0;
        if (_report["railPress-" + tag] is Dictionary<string, object?> entry)
        {
            entry["onAfter"] = on;
            entry["windowsAfter"] = windows;
            entry["reached"] = reached;
        }
        Check(reached, $"{tag}: a press of the first mod button reaches its mod (on {_pressOn0} to {on}, windows {_pressWindows0} to {windows})");
    }

    private static bool? OnState(IExternalModuleProvider provider, string key)
    {
        foreach (var button in provider.ToolbarButtons())
            if (button.Key == key)
                return button.On;
        return null;
    }

    private static int ScreenWindows(IExternalModuleProvider provider)
    {
        var n = 0;
        foreach (var window in provider.GuiWindows())
            if (!window.Screen)
                n++;
        return n;
    }
}
