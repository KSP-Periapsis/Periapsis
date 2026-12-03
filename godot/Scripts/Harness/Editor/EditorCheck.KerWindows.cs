// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 2069, <c>editor-part-mods -mods-ker-windows</c> (native mod layer on, Kerbal Engineer in the mod list): the VAB with the Kerbal X, the Kerbal
/// Engineer rail button pressed, its windows as first shown (<c>open</c>: owner, title, rectangle, draggable, the head panels they cover, and their
/// elements); each window closed by its own X (<c>closes</c>, overlays first); each reopened by its own route (an overlay by its tab, the Build window by
/// the rail button, <c>reopens</c>); then one overlay dragged by the head's move (<c>drag</c>: its rectangle and its tab's before and after).
/// Pictures: <c>ker-windows-open.png</c>, <c>ker-windows-closed.png</c>, <c>ker-windows-reopened.png</c>, <c>ker-windows-dragged.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    private const string KerOwnerPart = "KerbalEngineer";

    private void AddKerWindowsScript()
    {
        var report = new Dictionary<string, object?>();
        _report["kerWindows"] = report;
        var closes = new List<string>();
        var reopens = new List<string>();
        var drag = new Dictionary<string, object?>();
        var attempted = new HashSet<(string Owner, int Id)>();
        Do(() => Editor.LoadFile(System.IO.Path.Combine(_installPath, "Ships", "VAB", "Kerbal X.craft")));
        Wait(1.0);
        Do(() => PressModButton(report, KerOwnerPart));
        Wait(1.5);
        Do(() =>
        {
            KerSnapshot(report, "open");
            Shot("ker-windows-open.png");
        });
        // Each window is closed by its own X while one is still open (overlays first: the Build window's rail button turns them all off).
        for (var i = 0; i < 4; i++)
        {
            Do(() => KerCloseNext(closes, attempted));
            Wait(0.6);
        }
        Do(() =>
        {
            report["closes"] = closes.ToArray();
            KerSnapshot(report, "closed");
            var still = KerWindows(ExternalModules.Provider as Periapsis.ModHost.Native.NativeModuleProvider).Select(w => w.Owner).ToList();
            Check(still.Count == 0, $"every Kerbal Engineer window is closed by its X ({still.Count} still shown): " + string.Join(", ", still));
            Shot("ker-windows-closed.png");
        });
        // Each closed window is reopened by its own route: an overlay by its tab (a head click on the tab), the Build window by the rail button.
        Do(() => KerReopenAll(report, reopens));
        Wait(1.5);
        Do(() =>
        {
            report["reopens"] = reopens.ToArray();
            KerSnapshot(report, "reopened");
            Shot("ker-windows-reopened.png");
        });
        Do(() => KerCheckOverlays(report));
        Do(() => KerDragBegin(drag));
        Wait(0.6);
        Do(() =>
        {
            KerDragEnd(drag);
            report["drag"] = drag;
            KerSnapshot(report, "dragged");
            Shot("ker-windows-dragged.png");
        });
        // Plan 2078: the moved overlay keeps the player's place when it is closed and reopened in the same session (not its home).
        double movedX = 0, movedY = 0;
        var movedFound = false;
        Do(() =>
        {
            var w = KerWindows(ExternalModules.Provider as Periapsis.ModHost.Native.NativeModuleProvider).FirstOrDefault(x => x.Owner == KerVesselOverlay);
            movedFound = w is not null;
            movedX = w?.X ?? 0;
            movedY = w?.Y ?? 0;
        });
        var closesAfter = new List<string>();
        var attemptedAfter = new HashSet<(string Owner, int Id)>();
        var reopensAfter = new List<string>();
        for (var i = 0; i < 4; i++)
        {
            Do(() => KerCloseNext(closesAfter, attemptedAfter));
            Wait(0.6);
        }
        Do(() => KerReopenAll(new Dictionary<string, object?>(), reopensAfter));
        Wait(1.5);
        Do(() =>
        {
            var w = KerWindows(ExternalModules.Provider as Periapsis.ModHost.Native.NativeModuleProvider).FirstOrDefault(x => x.Owner == KerVesselOverlay);
            var kept = movedFound && w is not null && System.Math.Abs(w.X - movedX) < 1.0 && System.Math.Abs(w.Y - movedY) < 1.0;
            report["movedAfterReopen"] = new
            {
                before = $"{movedX:F0},{movedY:F0}",
                after = w is null ? "gone" : $"{w.X:F0},{w.Y:F0}",
                closes = closesAfter.ToArray(),
                reopens = reopensAfter.ToArray(),
                kept,
            };
            Check(kept, "the moved Vessel overlay keeps the player's place when it is closed and reopened");
            Shot("ker-windows-moved-reopened.png");
        });
    }

    /// <summary>Plan 2078: the Vessel overlay (the window the harness drags).</summary>
    private const string KerVesselOverlay = "KerbalEngineer.Editor.BuildOverlayVessel";

    /// <summary>The Kerbal Engineer windows drawn now (not the screen layers).</summary>
    private static List<ExternalGuiWindow> KerWindows(Periapsis.ModHost.Native.NativeModuleProvider? provider) =>
        provider?.GuiWindows().Where(w => !w.Screen && w.Owner.Contains(KerOwnerPart, System.StringComparison.Ordinal)).ToList()
        ?? new List<ExternalGuiWindow>();

    /// <summary>The Kerbal Engineer screen layers (drawn outside any window, no frame): an overlay's tab is one of their toggles.</summary>
    private static List<ExternalGuiWindow> KerScreens(Periapsis.ModHost.Native.NativeModuleProvider? provider) =>
        provider?.GuiWindows().Where(w => w.Screen && w.Owner.Contains(KerOwnerPart, System.StringComparison.Ordinal)).ToList()
        ?? new List<ExternalGuiWindow>();

    /// <summary>The tab of a Kerbal Engineer overlay (a captioned toggle in its owner's screen layer), or null.</summary>
    private static ExternalGuiElement? KerTabOf(Periapsis.ModHost.Native.NativeModuleProvider? provider, string owner) =>
        KerScreens(provider).Where(s => s.Owner == owner).SelectMany(s => s.Elements)
            .FirstOrDefault(e => e.Kind == ExternalGuiKind.Toggle && e.Key.Length > 0 && e.Text.Length > 0);

    /// <summary>Records the Kerbal Engineer windows under <paramref name="label"/>: owner, id, title, rectangle, draggable, and the head panels they cover.</summary>
    private void KerSnapshot(Dictionary<string, object?> report, string label)
    {
        var provider = ExternalModules.Provider as Periapsis.ModHost.Native.NativeModuleProvider;
        var windows = KerWindows(provider);
        var reserved = ModReservedHud.Rects().Select(r => ((double)r.Position.X, (double)r.Position.Y, (double)r.Size.X, (double)r.Size.Y)).ToList();
        var screen = GetViewport().GetVisibleRect().Size;
        report[label] = windows.Select(w => (object)new
        {
            owner = w.Owner,
            id = w.Id,
            title = w.Title,
            x = System.Math.Round(w.X),
            y = System.Math.Round(w.Y),
            width = System.Math.Round(w.Width),
            height = System.Math.Round(w.Height),
            draggable = w.Draggable,
            titleStrip = w.TitleStrip,
            styled = w.Look is not null,
            bottomGap = System.Math.Round(screen.Y - (w.Y + w.Height)),
            coversHead = GuiControlChecks.OverReserved(w, reserved),
            tab = KerTabOf(provider, w.Owner) is { } tab ? $"{tab.Key} '{tab.Text}' at {tab.X:F0},{tab.Y:F0} {tab.Width:F0}x{tab.Height:F0}" : "none",
        }).ToArray();
        report[label + "Reserved"] = reserved.Select(r => $"{r.Item1:F0},{r.Item2:F0} {r.Item3:F0}x{r.Item4:F0}").ToArray();
        report[label + "Button"] = provider?.ToolbarButtons().Where(b => b.Owner.Contains(KerOwnerPart, System.StringComparison.Ordinal))
            .Select(b => $"{b.Key} on={b.On}").ToArray();
    }

    /// <summary>
    /// Presses the close X of the next Kerbal Engineer window not yet tried (the overlays first), as a player's click does, and logs what the press did
    /// and whether the window went.
    /// </summary>
    private void KerCloseNext(List<string> closes, HashSet<(string Owner, int Id)> attempted)
    {
        var provider = ExternalModules.Provider as Periapsis.ModHost.Native.NativeModuleProvider;
        var layer = Flight!.ModSceneEditor?.Gui;
        // The untitled windows (the bottom overlays) first: a close of the Build window turns its overlays off with it.
        var next = KerWindows(provider).OrderBy(w => w.Title.Length > 0 ? 1 : 0).FirstOrDefault(w => !attempted.Contains((w.Owner, w.Id)));
        if (next is null || layer is null)
            return;
        attempted.Add((next.Owner, next.Id));
        var window = layer.Windows.FirstOrDefault(x => !x.Screen && x.Owner == next.Owner && x.Id == next.Id) ?? next;
        var box = ExternalGuiLayer.CloseBox(window);
        var takes = layer.Press(box.Position + box.Size / 2f);
        var gone = !KerWindows(provider).Any(w => w.Owner == next.Owner && w.Id == next.Id);
        // A mod's answer to a click comes in its next pass, so "gone" is read again at the closed snapshot (KerCheckClosed).
        closes.Add($"{next.Title}|{next.Owner}|{next.Id} press={takes} decision={provider?.LastGuiClose} gone={gone}");
        Check(takes, $"the close X of {next.Owner} takes the press");
    }

    /// <summary>
    /// Reopens every Kerbal Engineer window that is not shown: an overlay by a head click on its tab (its own route), the Build window by the rail button
    /// (its own route). Logs each one's result.
    /// </summary>
    private void KerReopenAll(Dictionary<string, object?> report, List<string> reopens)
    {
        var provider = ExternalModules.Provider as Periapsis.ModHost.Native.NativeModuleProvider;
        var layer = Flight!.ModSceneEditor?.Gui;
        var shown = KerWindows(provider).Select(w => w.Owner).ToHashSet();
        foreach (var owner in new[] { "KerbalEngineer.Editor.BuildOverlayVessel", "KerbalEngineer.Editor.BuildOverlayResources" })
        {
            if (shown.Contains(owner))
                continue;
            var tab = KerTabOf(provider, owner);
            if (tab is null || layer is null)
            {
                reopens.Add($"{owner}: no tab");
                continue;
            }
            var takes = layer.Press(new Godot.Vector2((float)(tab.X + tab.Width / 2), (float)(tab.Y + tab.Height / 2)));
            reopens.Add($"{owner} by tab {tab.Key} press={takes}");
        }
        if (!shown.Contains("KerbalEngineer.Editor.BuildAdvanced"))
        {
            PressModButton(report, KerOwnerPart);
            reopens.Add("KerbalEngineer.Editor.BuildAdvanced by rail button");
        }
    }

    /// <summary>
    /// Drags the Vessel overlay: a head press on its body (no control under it), then the head's move (what the pointer's motion sends) of 60 px left and
    /// 40 px up. Records the window's and its tab's rectangles before and after, and whether the window started a drag.
    /// </summary>
    /// <summary>
    /// The two bottom overlays, as reopened: each lies clear of the head's panels (the parts list, the staging, the bottom bar and the top bar), and the
    /// screen's edge. Records the rectangles it judged.
    /// </summary>
    private void KerCheckOverlays(Dictionary<string, object?> report)
    {
        var provider = ExternalModules.Provider as Periapsis.ModHost.Native.NativeModuleProvider;
        var reserved = ModReservedHud.Rects().Select(r => ((double)r.Position.X, (double)r.Position.Y, (double)r.Size.X, (double)r.Size.Y)).ToList();
        var overlays = KerWindows(provider).Where(w => w.Owner.StartsWith(ExternalGuiOwners.KerOverlayPrefix, System.StringComparison.Ordinal)).ToList();
        report["overlayCount"] = overlays.Count;
        var over = overlays.SelectMany(w => GuiControlChecks.OverReserved(w, reserved)).ToList();
        report["overlaysOverHead"] = over;
        Check(overlays.Count == 2, $"both Kerbal Engineer overlays are shown: {overlays.Count}");
        Check(KerWindows(provider).Any(w => w.Owner == "KerbalEngineer.Editor.BuildAdvanced"), "the Build window is shown again");
        Check(over.Count == 0, $"the overlays cover no head panel ({over.Count}): " + string.Join("; ", over.Take(3)));
    }

    private const string DragOwner = "KerbalEngineer.Editor.BuildOverlayVessel";

    private static readonly System.Collections.Generic.Dictionary<string, object?> DragState = new();

    /// <summary>
    /// The drag's start: a head press on the Vessel overlay's body (no control under it), then the head's move (what the pointer's motion sends) of 60 px
    /// left and 40 px up. The window's and its tab's rectangles before the move are recorded (<see cref="KerDragEnd"/> reads them after a frame).
    /// </summary>
    private void KerDragBegin(Dictionary<string, object?> drag)
    {
        var provider = ExternalModules.Provider as Periapsis.ModHost.Native.NativeModuleProvider;
        var layer = Flight!.ModSceneEditor?.Gui;
        var window = KerWindows(provider).FirstOrDefault(w => w.Owner == DragOwner);
        var tab = KerTabOf(provider, DragOwner);
        drag["found"] = window is not null;
        if (window is null || layer is null)
            return;
        DragState["x"] = window.X;
        DragState["y"] = window.Y;
        DragState["tabX"] = tab?.X ?? 0;
        DragState["tabY"] = tab?.Y ?? 0;
        drag["windowBefore"] = $"{window.X:F0},{window.Y:F0} draggable={window.Draggable}";
        drag["tabBefore"] = tab is null ? "none" : $"{tab.X:F0},{tab.Y:F0}";
        var body = new Godot.Vector2((float)(window.X + window.Width / 2), (float)(window.Y + window.Height - 8));
        var pressed = layer.Press(body);
        drag["pressTakesDrag"] = pressed;
        DragState["id"] = window.Id;
        drag["noteBeforeMove"] = provider?.WindowNote(DragOwner, window.Id) ?? "";
        provider?.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Move, "", -60, -40, WindowId: window.Id, Owner: window.Owner));
        drag["noteAfterMove"] = provider?.WindowNote(DragOwner, window.Id) ?? "";
    }

    /// <summary>The drag's end: the window and its tab after the move, and whether each moved by the head's delta.</summary>
    private void KerDragEnd(Dictionary<string, object?> drag)
    {
        var provider = ExternalModules.Provider as Periapsis.ModHost.Native.NativeModuleProvider;
        if (!DragState.ContainsKey("x"))
            return;
        var after = KerWindows(provider).FirstOrDefault(w => w.Owner == DragOwner);
        var afterTab = KerTabOf(provider, DragOwner);
        var x0 = (double)DragState["x"]!;
        var y0 = (double)DragState["y"]!;
        drag["windowAfter"] = after is null ? "gone" : $"{after.X:F0},{after.Y:F0}";
        drag["tabAfter"] = afterTab is null ? "none" : $"{afterTab.X:F0},{afterTab.Y:F0}";
        var windowMoved = after is not null && System.Math.Abs(after.X - (x0 - 60)) < 1.0 && System.Math.Abs(after.Y - (y0 - 40)) < 1.0;
        var tabMoved = afterTab is not null && System.Math.Abs(afterTab.X - ((double)DragState["tabX"]! - 60)) < 1.0
            && System.Math.Abs(afterTab.Y - ((double)DragState["tabY"]! - 40)) < 1.0;
        drag["windowMovedBy"] = windowMoved;
        drag["tabMovedWithWindow"] = tabMoved;
        Check(drag.TryGetValue("pressTakesDrag", out var took) && took is true, "a press on the Vessel overlay's body starts its drag");
        Check(windowMoved, "the Vessel overlay moves with the head's drag (60 px left, 40 px up)");
        Check(tabMoved, "the Vessel overlay's tab moves with the window");
        DragState.Clear();
    }
}
