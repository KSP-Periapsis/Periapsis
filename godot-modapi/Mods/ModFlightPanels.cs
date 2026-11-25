// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Mods;

/// <summary>
/// Plan 2029: a panel a mod head draws on the flight screen (the flight's readouts, drawn by a bundled mod). The head adds <see cref="Control"/> to the flight's
/// layer, places it when the flight lays out (<see cref="Place"/>, also on its own first frame), and gives it the snapshot each frame (<see cref="Refresh"/>). The core
/// reads no panel by name: it asks <see cref="ModFlightPanels.RightOfCentreRect"/> where the right-hand column's panels end.
/// </summary>
public interface IModFlightPanel
{
    /// <summary>The panel's name across mods (its mod and its own name joined, for example <c>Readouts/orbit</c>); the harness finds it by it.</summary>
    string Key { get; }

    /// <summary>The panel itself, added to the flight's layer by the head.</summary>
    Control Control { get; }

    /// <summary>
    /// True when the panel sits in the right-hand column beside the centre clear region (under the tool rail's left edge). The core's layout keeps the stage stack and
    /// the tool panels clear of such a panel (plan 321), and the career bar clear of it (plan 427).
    /// </summary>
    bool RightOfCentre { get; }

    /// <summary>Puts the panel where it goes for the current viewport. Called by the flight's layout and by the panel's own first frame.</summary>
    void Place();

    /// <summary>Shows the flight's snapshot (one call per rendered frame, cheap when nothing changed).</summary>
    void Refresh(in FlightHudSnapshot snapshot);

    /// <summary>The graphics setting that shows optional position rows (plan 337). A panel without such a row ignores it (the default).</summary>
    void SetCoordinatesVisible(bool visible)
    {
    }
}

/// <summary>
/// Plan 2029: the flight panels of every enabled mod head, gathered in the order the heads were found. The flight's layout and refresh call these, so the core names
/// no panel: a switched-off mod has no head, so none of its panels exists.
/// </summary>
public static class ModFlightPanels
{
    /// <summary>
    /// Every flight panel of every enabled mod head, in head order. Read once per process (the heads are found once and each keeps its own panels), since the flight
    /// asks for them every frame.
    /// </summary>
    private static readonly Lazy<IReadOnlyList<IModFlightPanel>> Panels =
        new(() => ModUi.Heads.SelectMany(head => head.FlightPanels).ToList(), LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Every flight panel of every enabled mod head, in head order (see <see cref="Panels"/>).</summary>
    public static IReadOnlyList<IModFlightPanel> All => Panels.Value;

    /// <summary>The panel with <paramref name="key"/> (ignoring case), or null when no enabled mod draws it (the harness reads panels this way).</summary>
    public static IModFlightPanel? Find(string key) =>
        All.FirstOrDefault(panel => string.Equals(panel.Key, key, StringComparison.OrdinalIgnoreCase));

    /// <summary>The first shown panel of the right-hand column, or null when none is shown (the harness reads its place).</summary>
    public static Control? RightOfCentreControl() => All.FirstOrDefault(panel => panel.RightOfCentre && panel.Control.Visible)?.Control;

    /// <summary>Plan 2029: the graphics setting that shows the position row (plan 337), given to every flight panel.</summary>
    public static void SetCoordinatesVisible(bool visible)
    {
        foreach (var panel in All)
            panel.SetCoordinatesVisible(visible);
    }

    /// <summary>Places every flight panel for the current layout.</summary>
    public static void PlaceAll()
    {
        foreach (var panel in All)
            panel.Place();
    }

    /// <summary>Gives every flight panel the snapshot.</summary>
    public static void RefreshAll(in FlightHudSnapshot snapshot)
    {
        foreach (var panel in All)
            panel.Refresh(snapshot);
    }

    /// <summary>
    /// The rectangle the right-hand column's panels cover (the union of the visible panels with <see cref="IModFlightPanel.RightOfCentre"/>), or null when none is shown.
    /// The core's stage-stack and career-bar layout reads it instead of naming a panel.
    /// </summary>
    public static Rect2? RightOfCentreRect()
    {
        Rect2? union = null;
        foreach (var panel in All)
        {
            if (!panel.RightOfCentre || !panel.Control.Visible)
                continue;
            var rect = new Rect2(panel.Control.Position, panel.Control.Size);
            union = union is { } soFar ? soFar.Merge(rect) : rect;
        }
        return union;
    }
}
