// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 2028, <c>editor-part-mods -mods-menu-tab</c> (native mod layer on, the full list): the Kerbal X's pod flown from the VAB. MechJeb's menu is up at the
/// flight's start; a head press (<c>ExternalGuiLayer.Press</c>, the path a player's click takes) on its Smart A.S.S. entry must change that entry and open
/// its window, and a head press on MechJeb's own menu tab (the screen-level "▲ MechJeb ▲" repeat button at the top right, not a rail button) must shut the menu.
/// Screen-level controls were never hit-tested by the head before plan 2028, so the tab press did nothing.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The MechJeb menu tab: a button whose text names MechJeb and carries the tab's arrow.</summary>
    private static bool IsMenuTab(ExternalGuiElement e) =>
        e.Kind == ExternalGuiKind.Button && e.Text.Contains("MechJeb", System.StringComparison.Ordinal)
        && (e.Text.Contains('▼') || e.Text.Contains('▲'));

    /// <summary>The tab among the screen layers' controls (a screen layer is drawn at the top of the screen, outside any window), or null.</summary>
    private static (ExternalGuiWindow Window, ExternalGuiElement Element)? MenuTab(Periapsis.ModHost.Native.NativeModuleProvider? provider)
    {
        if (provider is null)
            return null;
        foreach (var w in provider.GuiWindows())
            if (w.Screen)
                foreach (var e in w.Elements)
                    if (IsMenuTab(e))
                        return (w, e);
        return null;
    }

    private static ExternalGuiWindow? MechJebMenu(Periapsis.ModHost.Native.NativeModuleProvider? provider) =>
        provider?.GuiWindows().FirstOrDefault(w => !w.Screen && w.Owner == "MuMech.MechJebCore" && w.Title.StartsWith("MechJeb ", System.StringComparison.Ordinal));

    /// <summary>The menu is up or coming up (its window state NORMAL or OPENING, as the mod keeps it).</summary>
    private static bool MenuUp(string state) => state.Contains("NORMAL", System.StringComparison.Ordinal) || state.Contains("OPENING", System.StringComparison.Ordinal);

    /// <summary>
    /// A head press at a control's centre, then its release, as the player's click arrives at the layer. The window is taken where the head draws it
    /// (the layer's own list: a window the provider placed off the screen is kept on it). True when the layer took the press.
    /// </summary>
    private bool HeadPressCentre(ExternalGuiWindow window, ExternalGuiElement e)
    {
        var layer = Flight?.FlightHud?.ExternalGui;
        if (layer is null)
            return false;
        var drawn = layer.Windows.FirstOrDefault(w => w.Owner == window.Owner && w.Id == window.Id) ?? window;
        var p = new Vector2((float)(drawn.X + e.X + e.Width / 2), (float)(drawn.Y + e.Y + e.Height / 2));
        var hit = layer.Press(p);
        layer._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = p });
        return hit;
    }

    /// <summary>
    /// Plan 2047 (harness): the control the viewport's GUI routing gives a press at <paramref name="p"/> to, approximated as the last visible control
    /// (in tree order, so drawn last) with a mouse filter other than ignore whose rectangle holds the point. Empty when none.
    /// </summary>
    private string TopmostControlAt(Vector2 p)
    {
        Control? best = null;
        long bestKey = long.MinValue;
        long order = 0;
        // The draw order is the canvas layer's index first, then the tree order; a control in a higher canvas layer takes the press first.
        void Walk(Node n, int canvasLayer)
        {
            foreach (var child in n.GetChildren())
            {
                var layerHere = child is CanvasLayer cl ? cl.Layer : canvasLayer;
                order++;
                if (child is Control c && c.IsVisibleInTree() && c.MouseFilter != Control.MouseFilterEnum.Ignore && c.GetGlobalRect().HasPoint(p))
                {
                    var key = ((long)layerHere << 32) + order;
                    if (key >= bestKey)
                    {
                        bestKey = key;
                        best = c;
                    }
                }
                Walk(child, layerHere);
            }
        }
        Walk(GetTree().Root, 0);
        return best is null ? "" : $"{best.GetType().Name} '{best.Name}' {best.GetPath()} filter={best.MouseFilter} canvasLayer={bestKey >> 32}";
    }

    private static string MenuState(Periapsis.ModHost.Native.NativeModuleProvider? provider) =>
        string.Join(" ", provider?.ModuleStates("MechJebCore", "_unorderedComputerModules", "MechJebModuleMenu", "windowStat", "windowProgr").ToArray() ?? System.Array.Empty<string>());

    private void AddMechJebMenuTabScript()
    {
        var report = new Dictionary<string, object?>();
        _report["mechJebMenuTab"] = report;
        var menuAtStart = "";
        var railPresses = new int[1]; // plan 2047: Pressed signals the rail's MechJeb button emitted for the head's click
        Do(() => Check(Editor.LoadFile(System.IO.Path.Combine(_installPath, "Ships", "VAB", "Kerbal X.craft")), "the Kerbal X must load into the editor"));
        Wait(1.5);
        Do(() =>
        {
            Check(NativeProvider is not null, "the native mod layer must be on (PERIAPSIS_MODHOST_NATIVE=1)");
            report["noticesClosedInEditor"] = CloseFirstRunNotices();
            Editor.Scene.Camera.ClearFreeView();
            Editor.TopBar.LaunchButton!.EmitSignal(BaseButton.SignalName.Pressed);
        });
        Add(() => Flight is { HubActive: false } && Flight.Session!.VesselCount >= 1 && _stepSeconds > 4.0);
        Do(() =>
        {
            var provider = NativeProvider;
            report["noticesClosedAtFlightStart"] = CloseFirstRunNotices();
            provider?.GuiPass();
            report["cores"] = AutopilotCores();
            menuAtStart = MenuState(provider);
            report["menuAtStart"] = menuAtStart;
            var tab = MenuTab(provider);
            report["tab"] = tab is { } t ? $"'{t.Element.Text}' at {t.Element.X:F0},{t.Element.Y:F0} {t.Element.Width:F0}x{t.Element.Height:F0} key {t.Element.Key}" : "none";
            Check(tab is not null, "MechJeb's menu tab is drawn in flight: " + string.Join(" | ", WindowLines(provider)));
            Check(MenuUp(menuAtStart), "the menu is up at the flight's start (the mod keeps its state): " + menuAtStart);
            Shot("menu-tab-0-flight.png");
        });
        Wait(0.5);
        // Plan 2043: the stacking check sees the windows the flight opened, then the other MechJeb windows are closed through their close X (no window is
        // moved), and the head draws a frame before the entries are read.
        Do(() =>
        {
            var provider = NativeProvider;
            provider?.GuiPass();
            var layer = Flight?.FlightHud?.ExternalGui;
            CheckModWindowStacking(report);
            report["closedBeforePick"] = CloseModWindowsExceptMenu(layer, provider, MechJebMenu(provider)).ToArray();
        });
        Wait(0.5);
        Do(() =>
        {
            // A module entry first: the menu is up, so its entries are on screen. An entry another window covers in the head's drawing is not pressed
            // (the head would press that window): Smart A.S.S. when it is clear, else the first clear entry that is shut.
            var provider = NativeProvider;
            provider?.GuiPass();
            var layer = Flight?.FlightHud?.ExternalGui;
            var menu = MechJebMenu(provider);
            var drawn = layer?.Windows.ToList() ?? new List<ExternalGuiWindow>();
            // Plan 2034: every mod window open with the menu (MechJeb's Ascent Settings, Orbit Info, ...): no control starts above its title strip.
            var titles = GuiControlChecks.TitleStripProblems(drawn);
            report["titleStripProblems"] = titles;
            Check(titles.Count == 0, $"no control of a titled mod window starts above its title strip ({titles.Count}): " + string.Join("; ", titles.Take(4)));
            var at = drawn.FindIndex(w => menu is not null && w.Owner == menu.Owner && w.Id == menu.Id);
            // The menu as the head draws it: an entry is clear when no window the head draws in front of the menu covers its centre.
            var drawnMenu = menu is null ? null : drawn.FirstOrDefault(w => w.Owner == menu.Owner && w.Id == menu.Id) ?? menu;
            bool Clear(ExternalGuiWindow window, ExternalGuiElement e)
            {
                var px = window.X + e.X + e.Width / 2;
                var py = window.Y + e.Y + e.Height / 2;
                var front = at < 0 ? new List<ExternalGuiWindow>() : drawn.Skip(at + 1).ToList();
                return !front.Any(w => !w.Screen && px >= w.X && px < w.X + w.Width && py >= w.Y && py < w.Y + w.Height);
            }
            var entries = menu?.Elements.Where(e => e.Kind == ExternalGuiKind.Toggle && e.Key.Length > 0 && e.Value < 0.5f && !string.IsNullOrEmpty(e.Text)).ToList() ?? new();
            var pick = drawnMenu is null ? null
                : entries.FirstOrDefault(e => e.Text.Contains("Smart A.S.S", System.StringComparison.Ordinal) && Clear(drawnMenu, e))
                ?? entries.FirstOrDefault(e => Clear(drawnMenu, e));
            report["entriesShut"] = drawnMenu is null ? System.Array.Empty<string>()
                : entries.Select(e => $"'{e.Text}' clear={Clear(drawnMenu, e)}").ToArray();
            Check(menu is not null && pick is not null, "the menu lists a shut module entry that is not covered: " + string.Join(" | ", WindowLines(provider)));
            if (menu is null || pick is null)
                return;
            report["entryPicked"] = pick.Text;
            // Diagnostics: the entry's rectangle, its clip, and every element of the menu holding the press point (the head's hit order is the reverse).
            var dm = drawn.FirstOrDefault(w => w.Id == menu.Id && w.Owner == menu.Owner) ?? menu;
            var dpx = dm.X + pick.X + pick.Width / 2;
            var dpy = dm.Y + pick.Y + pick.Height / 2;
            var clip = pick.ClipIndex >= 0 && pick.ClipIndex < menu.Elements.Count ? menu.Elements[pick.ClipIndex] : null;
            report["entryDiag"] = $"rect {pick.X:F0},{pick.Y:F0} {pick.Width:F0}x{pick.Height:F0} enabled={pick.Enabled} clip={(clip is null ? "none" : $"{clip.Kind} {clip.X:F0},{clip.Y:F0} {clip.Width:F0}x{clip.Height:F0}")} drawnAt={dm.X:F0},{dm.Y:F0} point={dpx:F0},{dpy:F0}";
            report["elementsAtPoint"] = menu.Elements.Select((x, i) => (x, i)).Where(t => dpx >= dm.X + t.x.X && dpx < dm.X + t.x.X + t.x.Width && dpy >= dm.Y + t.x.Y && dpy < dm.Y + t.x.Y + t.x.Height)
                .Select(t => $"#{t.i} {t.x.Kind} key={t.x.Key.Length > 0} enabled={t.x.Enabled} clip={t.x.ClipIndex} '{t.x.Text}'").ToArray();
            var pressed = HeadPressCentre(menu, pick);
            report["entryPressTaken"] = pressed;
            report["entryPressLastTaken"] = provider?.LastInputTaken.ToArray();
            report["entryPressLastDropped"] = provider?.LastInputDropped.ToArray();
            Check(pressed, "the head's press lands on the entry '" + pick.Text + "'");
            // Diagnostics (plan 2028): which window the head's hit order finds at the entry's centre, then the entry's value and the provider's own click.
            var headLayer = Flight?.FlightHud?.ExternalGui;
            var headMenu = headLayer?.Windows.FirstOrDefault(w => w.Id == menu.Id && w.Owner == menu.Owner) ?? menu;
            var hitPoint = new Vector2((float)(headMenu.X + pick.X + pick.Width / 2), (float)(headMenu.Y + pick.Y + pick.Height / 2));
            report["entryHitOrder"] = headLayer is null ? "no layer" : string.Join(" | ", headLayer.Windows.Select((w, i) => (w, i))
                .Where(t => !t.w.Screen && hitPoint.X >= t.w.X && hitPoint.X < t.w.X + t.w.Width && hitPoint.Y >= t.w.Y && hitPoint.Y < t.w.Y + t.w.Height)
                .Select(t => $"#{t.i} {t.w.Owner} '{t.w.Title}' at {t.w.X:F0},{t.w.Y:F0}"));
            var fresh = provider?.GuiWindows().FirstOrDefault(w => w.Owner == menu.Owner && w.Id == menu.Id);
            var valueAfterHead = fresh?.Elements.FirstOrDefault(e => e.Key == pick.Key)?.Value;
            report["entryValueAfterHeadPress"] = valueAfterHead ?? -1f;
            if (provider is not null && valueAfterHead < 0.5f)
            {
                provider.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Click, pick.Key));
                report["entryValueAfterProviderClick"] = provider.GuiWindows().FirstOrDefault(w => w.Owner == menu.Owner && w.Id == menu.Id)?.Elements
                    .FirstOrDefault(e => e.Key == pick.Key)?.Value ?? -1f;
                report["entryProviderClickTaken"] = provider.LastInputTaken.ToArray();
            }
        });
        Wait(1.5);
        Do(() =>
        {
            var provider = NativeProvider;
            provider?.GuiPass();
            var lines = WindowLines(provider);
            report["windowsAfterEntry"] = lines;
            var picked = report.TryGetValue("entryPicked", out var name) ? name as string : null;
            var menu = MechJebMenu(provider);
            var entry = menu?.Elements.FirstOrDefault(e => e.Text == picked);
            report["entryAfter"] = entry is null ? "none" : $"{entry.Kind} value={entry.Value}";
            var opened = picked is not null && lines.Any(l => l.Contains("'" + picked + "'", System.StringComparison.Ordinal));
            Check(opened, "the module's window opened from its entry: " + string.Join(" | ", lines));
            Shot("menu-tab-1-smart.png");
        });
        Do(() =>
        {
            var provider = NativeProvider;
            var tab = MenuTab(provider);
            report["tabBeforePress"] = MenuState(provider);
            if (tab is not { } tb)
                return;
            // Plan 2047: a real mouse down and up pushed into the viewport (Godot's routing decides who takes it, as for the player's click), not a
            // direct call into the layer (plan 2028's check bypassed the routing, so a control under the tab's top-of-screen strip went unseen).
            var layer = Flight?.FlightHud?.ExternalGui;
            var drawn = layer?.Windows.FirstOrDefault(w => w.Owner == tb.Window.Owner && w.Id == tb.Window.Id) ?? tb.Window;
            var p = new Vector2((float)(drawn.X + tb.Element.X + tb.Element.Width / 2), (float)(drawn.Y + tb.Element.Y + tb.Element.Height / 2));
            report["tabPressAt"] = $"{p.X:F0},{p.Y:F0}";
            report["tabTopBarCover"] = TopmostControlAt(p);
            report["tabGuiInputBefore"] = Periapsis.GodotHead.Ui.ExternalGuiLayer.GuiInputCount;
            if (layer is not null)
            {
                var viewport = layer.GetViewport();
                viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = p, GlobalPosition = p });
                viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = p, GlobalPosition = p });
            }
            report["tabPressLastNote"] = Periapsis.GodotHead.Ui.ExternalGuiLayer.LastPressNote;
        });
        Wait(1.5);
        Do(() =>
        {
            var provider = NativeProvider;
            provider?.GuiPass();
            var state = MenuState(provider);
            report["menuAfterTabPress"] = state;
            report["tabGuiInputAfter"] = Periapsis.GodotHead.Ui.ExternalGuiLayer.GuiInputCount;
            report["tabGuiInputLast"] = Periapsis.GodotHead.Ui.ExternalGuiLayer.LastGuiInputNote;
            report["windowsRaw"] = provider?.GuiWindows().Where(w => !w.Screen).Select(w => $"{w.Owner} '{w.Title}' {w.X:F0},{w.Y:F0} {w.Width:F0}x{w.Height:F0}").ToArray();
            Check(MenuUp(menuAtStart) && !MenuUp(state), "the tab's press shuts the menu: " + state);
            Shot("menu-tab-2-after-tab.png");
        });
        // Plan 2047: the menu is shut now, so its tab is drawn at the top of the screen (the owner's placement). A real click there opens the menu.
        Wait(1.0);
        Do(() =>
        {
            var provider = NativeProvider;
            provider?.GuiPass();
            var layer = Flight?.FlightHud?.ExternalGui;
            var tab = MenuTab(provider);
            report["topTabBeforePress"] = tab is { } tt ? $"'{tt.Element.Text}' at {tt.Window.X + tt.Element.X:F0},{tt.Window.Y + tt.Element.Y:F0} {tt.Element.Width:F0}x{tt.Element.Height:F0}" : "none";
            report["topTabState"] = MenuState(provider);
            if (tab is not { } top || layer is null)
                return;
            var drawn = layer.Windows.FirstOrDefault(w => w.Owner == top.Window.Owner && w.Id == top.Window.Id) ?? top.Window;
            var p = new Vector2((float)(drawn.X + top.Element.X + top.Element.Width / 2), (float)(drawn.Y + top.Element.Y + top.Element.Height / 2));
            report["topTabPressAt"] = $"{p.X:F0},{p.Y:F0}";
            var viewport = layer.GetViewport();
            viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = p, GlobalPosition = p });
            viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = p, GlobalPosition = p });
        });
        Wait(1.5);
        Do(() =>
        {
            var provider = NativeProvider;
            provider?.GuiPass();
            var state = MenuState(provider);
            report["menuAfterTopTabPress"] = state;
            report["topTabPressLastNote"] = Periapsis.GodotHead.Ui.ExternalGuiLayer.LastPressNote;
            Check(MenuUp(state), "the tab at the top of the screen opens the menu: " + state);
            Shot("menu-tab-3-top-open.png");
        });
        // Plan 2053: MechJeb's "MJ" tile is no longer on the rail (ExternalToolbarRail.Hidden: the on-screen MechJeb tab above does the same). The
        // provider still lists the button (the mod keeps it), and the rail draws none of its tiles for it.
        Wait(1.0);
        Do(() =>
        {
            var provider = NativeProvider;
            provider?.GuiPass();
            var rail = Flight?.FlightHud?.Rail;
            report["flightToolbarScenes"] = provider?.ToolbarScenes().ToArray();
            var drawn = rail?.ExternalButtons.Count(b => b.Model.Owner == "MuMech.MechJebModuleMenu") ?? 0;
            var listed = provider?.ToolbarButtons().Any(b => b.Owner == "MuMech.MechJebModuleMenu") ?? false;
            report["railMechJebButton"] = drawn > 0 ? "drawn" : "none";
            report["providerListsMechJebButton"] = listed;
            Check(drawn == 0, "the rail shows no MechJeb tile in flight (ExternalToolbarRail.Hidden): " + string.Join(", ", rail?.ExternalButtons.Select(b => b.Model.Owner) ?? System.Array.Empty<string>()));
            Check(listed, "the provider still lists MechJeb's toolbar button (the rail hides it, the mod keeps it)");
            Shot("menu-rail-after.png");
        });
    }

    /// <summary>
    /// Plan 2043: in flight with the mod windows open, (a) a mod window the host placed (its first-show centring or a head panel's push) covers no other mod window
    /// when a place on the drawing area is clear of every other window and the head's panels; a window the mod placed itself keeps its place and is only reported;
    /// (b) every flight panel a mod draws (the readouts card) is below the mod window layer in the flight's child order, so a mod window draws over it.
    /// </summary>
    private void CheckModWindowStacking(Dictionary<string, object?> report)
    {
        var layer = Flight?.FlightHud?.ExternalGui;
        if (layer is null)
        {
            report["stacking"] = "no layer";
            Check(false, "the flight's mod window layer exists");
            return;
        }
        var windows = layer.Windows.Where(w => !w.Screen && w.Width > 0 && w.Height > 0).ToList();
        var reserved = Periapsis.GodotHead.Ui.ModReservedHud.Rects()
            .Select(r => ((double)r.Position.X, (double)r.Position.Y, (double)r.Size.X, (double)r.Size.Y)).ToList();
        var screen = layer.GetViewportRect().Size;
        var hostPlaced = windows.Select(w => Periapsis.ModHost.Native.NativeModuleProvider.GuiWindowHostPlaced(w.Owner, w.Id)).ToList();
        var provider = NativeProvider;
        var raw = (provider?.GuiWindows() ?? new List<ExternalGuiWindow>()).Where(r => !r.Screen).ToList();
        report["stackingWindows"] = windows.Select((w, i) =>
        {
            var r = raw.FirstOrDefault(x => x.Owner == w.Owner && x.Id == w.Id);
            var rawAt = r is null ? "no raw" : $"raw {r.X:F0},{r.Y:F0}";
            return $"{w.Owner} '{w.Title}' drawn {w.X:F0},{w.Y:F0} {w.Width:F0}x{w.Height:F0} {rawAt} hostPlaced={hostPlaced[i]}";
        }).ToArray();
        report["stackingScreen"] = $"{screen.X:F0}x{screen.Y:F0}";
        static bool Shares((double X, double Y, double W, double H) a, (double X, double Y, double W, double H) b) =>
            a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H;
        (double X, double Y, double W, double H) Rect(ExternalGuiWindow w) => (w.X, w.Y, w.Width, w.Height);
        // A place on the screen (an 8 px grid, the harness's own search) that is clear of the given rectangles.
        bool ClearPlace((double X, double Y, double W, double H) size, List<(double X, double Y, double W, double H)> obstacles)
        {
            for (var x = 0.0; x <= screen.X - size.W; x += 8)
                for (var y = 0.0; y <= screen.Y - size.H; y += 8)
                {
                    var at = (x, y, size.W, size.H);
                    if (!obstacles.Any(o => Shares(at, o)))
                        return true;
                }
            return false;
        }
        var problems = new List<string>();
        var overlaps = new List<string>();
        for (var i = 0; i < windows.Count; i++)
        {
            var a = windows[i];
            var others = windows.Where((_, j) => j != i).Select(Rect).ToList();
            foreach (var j in Enumerable.Range(0, windows.Count).Where(j => j != i && Shares(Rect(a), Rect(windows[j]))))
                overlaps.Add($"'{a.Title}' over '{windows[j].Title}' (hostPlaced a={hostPlaced[i]}, b={hostPlaced[j]})");
            if (!hostPlaced[i] || !others.Any(o => Shares(Rect(a), o)))
                continue;
            if (ClearPlace((0.0, 0.0, a.Width, a.Height), others.Concat(reserved).ToList()))
                problems.Add($"'{a.Title}' ({a.Owner}) overlaps another window though a clear place exists");
        }
        report["stackingOverlaps"] = overlaps.ToArray();
        report["stackingProblems"] = problems.ToArray();
        Check(problems.Count == 0, $"a mod window the host placed covers another window though a clear place exists ({problems.Count}): " + string.Join("; ", problems.Take(3)));
        // (b) z-order: every flight panel a mod draws sits below the mod window layer.
        var panels = Periapsis.GodotHead.Mods.ModFlightPanels.All.Select(p => p.Control).Where(c => c.IsInsideTree() && c.GetParent() == layer.GetParent()).ToList();
        var layerIndex = layer.GetIndex();
        report["zOrderPanels"] = panels.Select(p => $"{p.Name} index {p.GetIndex()} (layer {layerIndex})").ToArray();
        Check(panels.All(p => p.GetIndex() < layerIndex), "a mod's flight panel (the readouts card) is under the mod window layer, so the mod window draws over it");
    }

    /// <summary>
    /// Plan 2043 (harness): closes every mod window of the flight's layer except the menu, each through its close X pressed the way a player's click arrives
    /// (<c>ExternalGuiLayer.Press</c>, then the release). At most 12 closes; returns the windows closed. No window is moved.
    /// </summary>
    private List<string> CloseModWindowsExceptMenu(Periapsis.GodotHead.Ui.ExternalGuiLayer? layer, Periapsis.ModHost.Native.NativeModuleProvider? provider, ExternalGuiWindow? menu)
    {
        var result = new List<string>();
        if (layer is null || provider is null)
            return result;
        // Each window is pressed once: a window that stays open (the mod shows it again) is reported, not pressed again.
        var pressed = new HashSet<(string Owner, int Id)>();
        for (var n = 0; n < 16; n++)
        {
            var target = layer.Windows.FirstOrDefault(w => !w.Screen && w.Width > 0 && w.Height > 0
                && !(menu is not null && w.Owner == menu.Owner && w.Id == menu.Id) && !pressed.Contains((w.Owner, w.Id)));
            if (target is null)
                break;
            pressed.Add((target.Owner, target.Id));
            var box = Periapsis.GodotHead.Ui.ExternalGuiLayer.CloseBox(target);
            var p = new Vector2(box.Position.X + box.Size.X / 2f, box.Position.Y + box.Size.Y / 2f);
            layer.Press(p);
            layer._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = p });
            provider.GuiPass();
            var stillOpen = provider.GuiWindows().Any(w => !w.Screen && w.Owner == target.Owner && w.Id == target.Id);
            result.Add($"'{target.Title}' {target.Owner}: {(stillOpen ? "still open" : "closed")}");
        }
        return result;
    }
}
