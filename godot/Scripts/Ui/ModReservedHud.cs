// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plan 2036: the head's own panels a mod window must not cover when it is first shown: the editor's top bar, the space centre card and the staging
/// panels. A panel adds itself when it enters the tree and leaves the list when it exits; the mod layer reports the rectangles of the panels shown
/// (<see cref="ExternalGuiLayer"/>) to the window layer, which moves a mod window first shown over one of them.
/// </summary>
public static class ModReservedHud
{
    private static readonly List<Control> Panels = new();

    /// <summary>When each registered panel last entered the tree (ms, the engine's clock).</summary>
    private static readonly Dictionary<Control, ulong> EnteredAt = new();

    /// <summary>
    /// How long a panel that has just entered the tree may still have no size (its first layout): a mod window's first show waits for it (
    /// <see cref="Pending"/>), so a panel laid out a frame late is not missed.
    /// </summary>
    private const ulong LayoutGraceMs = 1000;

    /// <summary>Registers a panel (once); it is listed while it is in the tree.</summary>
    public static void Add(Control panel)
    {
        if (!Panels.Contains(panel))
            Panels.Add(panel);
        if (panel.IsInsideTree())
            EnteredAt[panel] = Time.GetTicksMsec();
        panel.TreeEntered += () =>
        {
            EnteredAt[panel] = Time.GetTicksMsec();
            if (!Panels.Contains(panel))
                Panels.Add(panel);
        };
        panel.TreeExited += () =>
        {
            Panels.Remove(panel);
            EnteredAt.Remove(panel);
        };
    }

    /// <summary>
    /// Whether a registered panel is shown but has no size yet, within its first moments in the tree: a mod window's first show is then judged on a
    /// later pass (the window layer's rule for a window with no size).
    /// </summary>
    public static bool Pending()
    {
        var now = Time.GetTicksMsec();
        foreach (var panel in Panels)
            if (panel.IsInsideTree() && panel.IsVisibleInTree() && (panel.Size.X <= 0f || panel.Size.Y <= 0f)
                && EnteredAt.TryGetValue(panel, out var entered) && now - entered < LayoutGraceMs)
                return true;
        return false;
    }

    /// <summary>
    /// The shown panels' rectangles as the window layer reads them (<c>NativeModuleProvider.GuiReservedSource</c>): (X, Y, width, height) in screen
    /// pixels, origin top left, the frame the mod windows are drawn in.
    /// </summary>
    public static IReadOnlyList<(float X, float Y, float W, float H)> Reserved()
    {
        var rects = Rects();
        var list = new List<(float X, float Y, float W, float H)>(rects.Count);
        foreach (var r in rects)
            list.Add(((float)r.Position.X, (float)r.Position.Y, (float)r.Size.X, (float)r.Size.Y));
        return list;
    }

    /// <summary>The rectangles (screen pixels, origin top left) of the registered panels that are shown now.</summary>
    public static List<Rect2> Rects()
    {
        var rects = new List<Rect2>(Panels.Count);
        foreach (var panel in Panels)
            if (panel.IsInsideTree() && panel.IsVisibleInTree() && panel.Size.X > 0f && panel.Size.Y > 0f)
                rects.Add(panel.GetGlobalRect());
        return rects;
    }
}
