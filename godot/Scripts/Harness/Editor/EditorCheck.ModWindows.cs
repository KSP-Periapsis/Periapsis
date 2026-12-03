// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.ModHost.Native;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1684: mod windows used as a player uses them. <c>editor-part-mods -mods-scansat-windows</c> (native layer on, <c>PERIAPSIS_MODHOST_NATIVE_MODS</c>
/// naming <c>SCANsat</c>): in the space centre SCANsat's big map is opened from its button and its drop-downs (body, map type, resource) and layer toggles
/// are used; each choice must take effect (the window's caption or the toggle's state changes, the map is painted again). <c>hub-scansat-*.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>One line per element of a window: index, kind, key, text or choices, value.</summary>
    private static string[] ElementLines(ExternalGuiWindow w) =>
        w.Elements.Select((e, i) => $"{i} {e.Kind} [{e.Key}] '{e.Text.Replace("\n", " ")}'{(e.Choices.Count > 0 ? " {" + string.Join("|", e.Choices) + "}" : "")} v={e.Value} at {e.X:F0},{e.Y:F0} {e.Width:F0}x{e.Height:F0}{(e.Enabled ? "" : " disabled")}").ToArray();

    private void AddScansatWindowsScript()
    {
        var report = new Dictionary<string, object?>();
        _report["scansatWindows"] = report;
        Do(() => Flight!.CloseEditor());
        Wait(0.8);
        Do(() =>
        {
            var provider = NativeProvider;
            Check(provider is not null, "the native mod layer must be on (PERIAPSIS_MODHOST_NATIVE=1)");
            var key = provider?.ToolbarButtons().FirstOrDefault(b => b.Owner.Contains("SCANsat", System.StringComparison.Ordinal))?.Key;
            Check(key is not null, "SCANsat's space-centre button is up");
            report["filled"] = FillScansatAltimetry();
            report["visited"] = VisitScansatBody("Mun");
            if (key is not null)
                provider!.ToolbarPress(key);
        });
        Wait(3.0);
        Do(() =>
        {
            var provider = NativeProvider!;
            var windows = provider.GuiWindows().Where(w => !w.Screen).ToList();
            report["windowsAtOpen"] = windows.Select(w => $"{w.Owner} '{w.Title}' {w.Elements.Count} elements").ToArray();
            foreach (var w in windows)
                report["elements:" + w.Title] = ElementLines(w);
            Shot("hub-scansat-open.png");
        });
        // The drop-downs: each opens its list (a child of the toggle pressed), a choice other than the current one is clicked, and the list must close
        // and the choice take effect (the map's title changes, or the map is painted again for a projection).
        foreach (var name in new[] { "Map Type", "Celestial Body", "Projection", "Resource" })
            AddScansatDropDown(report, name);
        // The layer toggles down the left: each click must flip it and change what the window shows; a second click puts it back.
        for (var n = 0; n < 7; n++)
            AddScansatLayerToggle(report, n);
        Do(() =>
        {
            var provider = NativeProvider!;
            report["modExceptions"] = provider.Digest.Total;
            report["exceptionGroups"] = provider.Digest.Groups.Select(g => $"x{g.Count} {g.Type} at {g.Site}").ToArray();
            Check(provider.Digest.Total == 0, "no mod exception: " + provider.Digest.Total);
        });
    }

    /// <summary>
    /// Plan 1843: SCANsat's drop-down lists only the bodies it holds data for (<c>RecursiveCelestialBodies</c> keeps a body with <c>getData</c> set), and
    /// a new game holds the home body alone, so the list has one choice and the check could not pick one. A player who has been to the body has that
    /// data: this gives it the way the controller does for a visit (<c>addToBodyData</c> with a new <c>SCANdata</c>). Returns what was done.
    /// </summary>
    private static string VisitScansatBody(string bodyName)
    {
        try
        {
            var scansat = Newest("SCANsat", "SCANsat.SCANcontroller");
            var controllerType = scansat?.GetType("SCANsat.SCANcontroller");
            var controller = controllerType?.GetProperty("controller", AnyStatic)?.GetValue(null);
            var body = Newest("Assembly-CSharp", "FlightGlobals")?.GetType("FlightGlobals")?.GetMethod("GetBodyByName", AnyStatic)?.Invoke(null, new object[] { bodyName });
            if (controller is null || body is null)
                return $"not visited (controller {controller is not null}, body {body is not null})";
            var dataType = scansat!.GetType("SCANsat.SCAN_Data.SCANdata");
            var getData = controllerType!.GetMethod("getData", AnyInstance, null, new[] { typeof(string) }, null);
            if (getData?.Invoke(controller, new object[] { bodyName }) is not null)
                return $"{bodyName} already has SCANsat data";
            // The constructor is internal to SCANsat: found with its non-public flags.
            var data = System.Activator.CreateInstance(dataType!, AnyInstance, null, new object[] { body }, null);
            controllerType.GetMethod("addToBodyData", AnyInstance)?.Invoke(controller, new[] { body, data });
            return $"SCANsat data made for {bodyName}";
        }
        catch (System.Exception e)
        {
            return "visit failed: " + (e.InnerException ?? e).Message;
        }
    }

    private static ExternalGuiWindow? ScansatBigMap() => NativeProvider?.GuiWindows().FirstOrDefault(w => w.Owner == "Canvas:SCAN_BigMap");

    /// <summary>What the big map shows, as one comparable text: its title, its pictures' versions and its element count.</summary>
    private static string ScansatShows()
    {
        var big = ScansatBigMap();
        if (big is null)
            return "closed";
        var title = big.Elements.FirstOrDefault(e => e.Kind == ExternalGuiKind.Label && e.Text.StartsWith("S.C.A.N.", System.StringComparison.Ordinal))?.Text ?? "";
        var pics = string.Join(",", big.Elements.Where(e => e.Kind == ExternalGuiKind.Texture).Select(e => e.TextureName + "@" + ExternalTextures.VersionOf(e.TextureName)));
        return $"{title} | {big.Elements.Count} elements | {pics}";
    }

    private static string ScansatTitle(string shows) => shows.Split(" | ")[0];

    private void AddScansatDropDown(Dictionary<string, object?> report, string caption)
    {
        var state = new Dictionary<string, object?>();
        report["dropDown " + caption] = state;
        string before = "";
        string? toggleKey = null;
        Do(() =>
        {
            // The resource drop-down shows only with the resource layer on (the left column's last toggle).
            var big = ScansatBigMap();
            if (caption == "Resource" && big?.Elements.Any(e => e.Kind == ExternalGuiKind.Toggle && e.Text == caption) == false
                && big.Elements.Where(e => e.Kind == ExternalGuiKind.Toggle && e.X < 100).LastOrDefault() is { } layer)
            {
                NativeProvider!.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Click, layer.Key));
                state["resourceLayerOn"] = true;
            }
        });
        Wait(0.6);
        Do(() =>
        {
            var big = ScansatBigMap();
            var toggle = big?.Elements.FirstOrDefault(e => e.Kind == ExternalGuiKind.Toggle && e.Text == caption);
            // The resource drop-down stays hidden when the mod lists one resource: its list is the install's crustal distributions of the bodies that
            // exist (PLANETARY/GLOBAL/BIOME_RESOURCE nodes, read through ResourceCache), and on the stock bodies with this resource pack that is Ore alone,
            // as in the original [C, plan 1685: with the outer-planets pack's bodies it lists 8 and the drop-down works]. Reported, not failed.
            if (toggle is null && caption == "Resource")
            {
                state["notShown"] = "the mod's resource list: " + string.Join(", ", NativeProvider!.DumpComponents("SCAN_BigMap", "bigInterface")
                    .Where(l => l.StartsWith("resources=", System.StringComparison.Ordinal) || l.StartsWith("currentResource", System.StringComparison.Ordinal)));
                state["resourceLayerShows"] = ScansatShows();
                return;
            }
            Check(toggle is not null, $"SCANsat's {caption} drop-down is shown: " + string.Join(", ", big?.Elements.Where(e => e.Kind == ExternalGuiKind.Toggle).Select(e => e.Text) ?? System.Array.Empty<string>()));
            if (toggle is null)
                return;
            toggleKey = toggle.Key;
            before = ScansatShows();
            NativeProvider!.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Click, toggle.Key));
        });
        Wait(0.5);
        Do(() =>
        {
            if (toggleKey is null)
                return;
            var items = Items();
            state["choices"] = items.Select(e => e.Text).ToArray();
            Check(items.Count >= 2, $"the {caption} list opened with its choices: {items.Count}");
            Shot("hub-scansat-" + caption.Replace(" ", "").ToLowerInvariant() + "-list.png");
        });
        Wait(0.3);
        Do(() =>
        {
            if (toggleKey is null)
                return;
            var items = Items();
            var title = ScansatTitle(before);
            // A choice the title does not name already (the map type or body shown), else the second (a projection is not in the title).
            var pick = (caption == "Projection" ? null : items.FirstOrDefault(e => e.Text.Length > 0 && !title.Contains(e.Text, System.StringComparison.Ordinal)))
                ?? items.Skip(1).FirstOrDefault();
            state["picked"] = pick?.Text;
            if (pick is not null)
                NativeProvider!.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Click, pick.Key));
        });
        Wait(1.5);
        Do(() =>
        {
            if (toggleKey is null)
                return;
            NativeProvider!.GuiPass();
            var after = ScansatShows();
            state["before"] = before;
            state["after"] = after;
            var open = Items().Count > 0;
            state["listOpenAfterChoice"] = open;
            Check(!open, $"the {caption} list closed after the choice");
            Check(after != before, $"the {caption} choice took effect: '{before}' -> '{after}'");
            if (state.TryGetValue("picked", out var p) && p is string picked && caption is "Map Type" or "Celestial Body")
                Check(ScansatTitle(after).Contains(picked, System.StringComparison.Ordinal), $"the map's title names the choice '{picked}': {ScansatTitle(after)}");
            Shot("hub-scansat-" + caption.Replace(" ", "").ToLowerInvariant() + ".png");
        });

        List<ExternalGuiElement> Items() =>
            ScansatBigMap()?.Elements.Where(e => e.Kind == ExternalGuiKind.Button && e.Key.StartsWith(toggleKey + "/", System.StringComparison.Ordinal)).ToList() ?? new();
    }

    private void AddScansatLayerToggle(Dictionary<string, object?> report, int index)
    {
        string before = "";
        double value = -1;
        Do(() =>
        {
            var layers = ScansatBigMap()?.Elements.Where(e => e.Kind == ExternalGuiKind.Toggle && e.X < 100).ToList();
            if (layers is null || layers.Count <= index)
                return;
            before = ScansatShows();
            value = layers[index].Value;
            NativeProvider!.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Click, layers[index].Key));
        });
        Wait(1.0);
        Do(() =>
        {
            NativeProvider!.GuiPass();
            var layers = ScansatBigMap()?.Elements.Where(e => e.Kind == ExternalGuiKind.Toggle && e.X < 100).ToList();
            if (layers is null || layers.Count <= index || value < 0)
                return;
            var after = ScansatShows();
            // The map is painted a few rows a frame, so its pictures change anyway: the layout (title, element count, picture names) is what a layer
            // with an element of its own changes (grid, legend); a colour or overlay layer changes only the painting.
            static string Layout(string s) => string.Join(" | ", s.Split(" | ").Take(2)) + " | " + string.Join(",", (s.Split(" | ").Skip(2).FirstOrDefault() ?? "").Split(",").Select(q => q.Split("@")[0]));
            report[$"layer {index}"] = $"{value} -> {layers[index].Value}; layout changed {Layout(after) != Layout(before)}, pictures changed {after != before}";
            Check((layers[index].Value > 0.5) != (value > 0.5), $"layer toggle {index} flipped");
            NativeProvider.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Click, layers[index].Key)); // back as it was
        });
        Wait(0.5);
    }

    /// <summary>One window's controls as a comparable text (kind, caption, value, enabled; pictures and positions left out).</summary>
    private static string WindowState(ExternalGuiWindow w) =>
        w.Owner + "/" + w.Title + ":" + string.Join(";", w.Elements.Where(e => e.Kind != ExternalGuiKind.Texture && e.Kind != ExternalGuiKind.ScrollView)
            .Select(e => $"{(int)e.Kind},{e.Text},{e.Value:G4},{e.Enabled}"));

    /// <summary>Every mod window (not the screen layers) as comparable text, keyed by owner and title.</summary>
    private static Dictionary<string, string> ModWindowStates() =>
        (NativeProvider?.GuiWindows().Where(w => !w.Screen) ?? Enumerable.Empty<ExternalGuiWindow>())
        .GroupBy(w => w.Owner + " '" + w.Title + "'").ToDictionary(g => g.Key, g => string.Join("||", g.Select(WindowState)));

    /// <summary>What changed between two window states: windows opened or closed, and the windows whose controls changed.</summary>
    private static string Changes(Dictionary<string, string> before, Dictionary<string, string> after)
    {
        var parts = new List<string>();
        parts.AddRange(after.Keys.Except(before.Keys).Select(k => "opened " + k));
        parts.AddRange(before.Keys.Except(after.Keys).Select(k => "closed " + k));
        parts.AddRange(after.Keys.Intersect(before.Keys).Where(k => after[k] != before[k]).Select(k => "changed " + k));
        return string.Join("; ", parts);
    }

    private sealed record SweepItem(string Window, string Key, string Kind, string Text, int Depth);

    /// <summary>
    /// Plan 1684, <c>editor-part-mods -mods-window-sweep</c> (native layer on with the mods named in <c>PERIAPSIS_MODHOST_NATIVE_MODS</c>): the Kerbal X on
    /// the pad; every mod toolbar button pressed once, then every button and toggle of every mod window clicked once (the windows those clicks open too,
    /// one level), each in its own frame. Each click is recorded as what it did: opened or closed a window, changed a window's controls, nothing visible,
    /// or threw (the mod exception count rose). Close buttons go last in their window. <c>sweepClicks</c> in the report, <c>sweep-*.png</c>.
    /// </summary>
    private void AddModWindowSweepScript()
    {
        var report = new Dictionary<string, object?>();
        _report["windowSweep"] = report;
        var queue = new LinkedList<SweepItem>();
        var swept = new HashSet<string>();
        var results = new List<string>();
        var buttons = new List<string>();
        Do(() => Check(Editor.LoadFile(System.IO.Path.Combine(_installPath, "Ships", "VAB", "Kerbal X.craft")), "the Kerbal X must load into the editor"));
        Wait(1.5);
        Do(() =>
        {
            CloseFirstRunNotices();
            Editor.Scene.Camera.ClearFreeView();
            Editor.TopBar.LaunchButton!.EmitSignal(BaseButton.SignalName.Pressed);
        });
        Add(() => Flight is { HubActive: false } && Flight.Session!.VesselCount >= 1 && _stepSeconds > 4.0);
        Do(() =>
        {
            var provider = NativeProvider;
            Check(provider is not null, "the native mod layer must be on (PERIAPSIS_MODHOST_NATIVE=1)");
            report["noticesClosed"] = CloseFirstRunNotices();
            report["windowsAtStart"] = WindowLines(provider);
            foreach (var b in provider?.ToolbarButtons().ToList() ?? new())
            {
                var before = ModWindowStates();
                var thrown = provider!.Digest.Total;
                provider.ToolbarPress(b.Key);
                provider.GuiPass();
                var change = Changes(before, ModWindowStates());
                // A window the mod kept open from its own saved state closes on the first press: press again so its window is swept.
                if (change.StartsWith("closed", System.StringComparison.Ordinal) && !change.Contains("opened", System.StringComparison.Ordinal))
                {
                    provider.ToolbarPress(b.Key);
                    provider.GuiPass();
                    change += "; pressed again: " + Changes(before, ModWindowStates());
                }
                buttons.Add($"{b.Owner} [{b.Key}]: {(provider.Digest.Total > thrown ? "THREW " : "")}{(change.Length == 0 ? "nothing visible" : change)}");
            }
            report["toolbarButtons"] = buttons;
        });
        Wait(1.5); // the autopilot's menu slides in over a few frames
        Do(() => Shot("sweep-windows.png"));
        for (var step = 0; step < 600; step++)
        {
            Do(() =>
            {
                var provider = NativeProvider;
                if (provider is null)
                    return;
                // The windows not yet swept, their buttons and toggles, close buttons last. A window a click opened is swept next (its controls go to the
                // front), before a later click can close it again.
                void Take(ExternalGuiWindow w, bool front)
                {
                    var name = w.Owner + " '" + w.Title + "'";
                    if (w.Screen || w.Owner is "ToolbarControl_NS.IntroWindowClass" or "ClickThroughFix.OneTimePopup" || !swept.Add(name))
                        return;
                    var items = w.Elements.Where(e => e.Kind is ExternalGuiKind.Button or ExternalGuiKind.Toggle && e.Key.Length > 0 && e.Enabled)
                        .OrderBy(e => e.Text.Trim() is "X" or "x" or "Close" or "close" ? 1 : 0)
                        .Select(e => new SweepItem(name, e.Key, e.Kind.ToString(), e.Text.Replace("\n", " ").Trim(), 0)).ToList();
                    if (front)
                        for (var i = items.Count - 1; i >= 0; i--)
                            queue.AddFirst(items[i]);
                    else
                        foreach (var it in items)
                            queue.AddLast(it);
                }
                if (queue.Count == 0)
                    foreach (var w in provider.GuiWindows())
                        Take(w, front: false);
                if (queue.Count == 0)
                    return;
                var item = queue.First!.Value;
                queue.RemoveFirst();
                var window = provider.GuiWindows().FirstOrDefault(w => w.Owner + " '" + w.Title + "'" == item.Window);
                if (window is null || window.Elements.All(e => e.Key != item.Key))
                {
                    results.Add($"{item.Window} | {item.Kind} '{item.Text}' | skipped: {(window is null ? "window gone" : "control gone")}");
                    return;
                }
                var before = ModWindowStates();
                var thrown = provider.Digest.Total;
                provider.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Click, item.Key));
                var change = Changes(before, ModWindowStates());
                var taken = provider.LastInputTaken.Contains(item.Key);
                results.Add($"{item.Window} | {item.Kind} '{item.Text}' | " + (provider.Digest.Total > thrown ? "THREW " + (provider.Digest.Total - thrown) + " " : "")
                    + (change.Length > 0 ? change : taken ? "nothing visible" : "click not taken"));
                foreach (var w in provider.GuiWindows().Where(w => !before.ContainsKey(w.Owner + " '" + w.Title + "'")))
                    Take(w, front: true);
            });
            Wait(0.1);
        }
        Do(() =>
        {
            var provider = NativeProvider;
            report["sweepClicks"] = results.ToArray();
            report["sweepWindows"] = swept.ToArray();
            report["sweepLeft"] = queue.Count;
            report["summary"] = results.GroupBy(r => r.Split(" | ")[0]).Select(g =>
                $"{g.Key}: {g.Count()} clicked, {g.Count(r => r.Contains("| THREW", System.StringComparison.Ordinal))} threw, "
                + $"{g.Count(r => r.EndsWith("nothing visible", System.StringComparison.Ordinal))} nothing visible, "
                + $"{g.Count(r => r.EndsWith("click not taken", System.StringComparison.Ordinal))} not taken, {g.Count(r => r.Contains("skipped", System.StringComparison.Ordinal))} skipped").ToArray();
            report["modExceptions"] = provider?.Digest.Total ?? -1;
            report["exceptionGroups"] = provider?.Digest.Groups.Select(g => $"x{g.Count} {g.Type} at {g.Site}").ToArray();
            // Diagnostics for the main map's biome cache (plan 1684): its controller's fields.
            var field = provider?.DumpComponents("SCAN_MainMap").FirstOrDefault(l => l.EndsWith("=<SCAN_UI_MainMap>", System.StringComparison.Ordinal))?.Split('=')[0];
            if (field is not null)
                report["mainMapInterface"] = provider!.DumpComponents("SCAN_MainMap", field).ToArray();
            Shot("sweep-end.png");
        });
    }

    /// <summary>The visual enhancements mod's config editor (its own toolbar button in the space centre; the window's title names the mod's version).</summary>
    private static ExternalGuiWindow? EveWindow() =>
        NativeProvider?.GuiWindows().FirstOrDefault(w => !w.Screen && w.Title.Contains("Config Editor", System.StringComparison.Ordinal)
            && (w.Title.Contains("EVE", System.StringComparison.Ordinal) || w.Owner.Contains("EVE", System.StringComparison.Ordinal)));

    /// <summary>The window's text as one list: its labels and buttons' captions, in order.</summary>
    private static string[] EveTexts(ExternalGuiWindow w) =>
        w.Elements.Where(e => e.Text.Length > 0).Select(e => $"{e.Kind}:{e.Text}").ToArray();

    /// <summary>
    /// Plan 2020, <c>editor-part-mods -mods-eve-config</c> (native layer on, the full <c>PERIAPSIS_MODHOST_NATIVE_MODS</c> list): the space centre's EVE
    /// button opens its config editor; the window must show a manager's configs, not "No config!". The manager selector's arrows are pressed once
    /// per manager and each manager's text is recorded. <c>hub-eve-*.png</c>.
    /// </summary>
    private void AddEveConfigScript()
    {
        var report = new Dictionary<string, object?>();
        _report["eveConfig"] = report;
        Do(() => Flight!.CloseEditor());
        Wait(0.8);
        Do(() =>
        {
            var provider = NativeProvider;
            Check(provider is not null, "the native mod layer must be on (PERIAPSIS_MODHOST_NATIVE=1)");
            report["toolbarOwners"] = provider?.ToolbarButtons().Select(b => b.Owner).ToArray();
            var key = provider?.ToolbarButtons().FirstOrDefault(b => b.Owner.Contains("EVE", System.StringComparison.Ordinal)
                || b.Owner.Contains("Environmental", System.StringComparison.Ordinal))?.Key;
            Check(key is not null, "EVE's space-centre button is up");
            if (key is not null)
                provider!.ToolbarPress(key);
        });
        Wait(3.0);
        Do(() =>
        {
            var w = EveWindow();
            Check(w is not null, "EVE's config editor window is open");
            report["windowsAtOpen"] = NativeProvider?.GuiWindows().Where(x => !x.Screen).Select(x => $"{x.Owner} '{x.Title}'").ToArray();
            if (w is null)
                return;
            report["texts:first"] = EveTexts(w);
            report["choices:first"] = w.Elements.Where(e => e.Choices.Count > 0).Select(e => e.Choices.ToArray()).ToArray();
            Shot("hub-eve-open.png");
        });
        // The manager selector's "→" arrow is pressed once per manager. Each manager's text is read after the press. The pack has EVE configs for
        // the PQS manager, clouds, shadows, city lights and texture config; it has none for atmosphere or terrain, and the window says so for those.
        var seen = new List<string>();
        for (var step = 0; step < 7; step++)
        {
            var n = step;
            Do(() =>
            {
                var w = EveWindow();
                Check(w is not null, $"EVE's config editor is still open at manager {n}");
                if (w is null)
                    return;
                var label = w.Elements.FirstOrDefault(e => e.Kind == ExternalGuiKind.Label)?.Text ?? "?";
                var texts = EveTexts(w);
                var noConfig = texts.Any(t => t.Contains("No config!", System.StringComparison.Ordinal));
                seen.Add($"{label}:{(noConfig ? "no config" : "lists configs")}");
                report[$"manager:{n}"] = label;
                report[$"texts:{n}"] = texts;
                if (label == "CloudsManager" && !noConfig)
                    Shot("hub-eve-after.png");
                // Clouds, city lights, shadows, PQS manager and texture config list their config's path (a label under the install's BoulderCo folder);
                // atmosphere and terrain have no config node in this pack, so the window says so, as the original does.
                if (label is "CloudsManager" or "CityLightsManager" or "ShadowManager" or "PQSManagerClass" or "TextureConfig")
                    Check(!noConfig && texts.Any(t => t.StartsWith("Label:BoulderCo/", System.StringComparison.Ordinal)),
                        $"{label} lists its config (a BoulderCo path) and no 'No config!'");
                else
                    Check(noConfig, $"{label} has no config node in this pack, so the window says 'No config!'");
                var next = w?.Elements.FirstOrDefault(e => e.Kind == ExternalGuiKind.Button && e.Text.Trim() == "→");
                if (next is not null && n < 6)
                    NativeProvider!.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Click, next.Key));
            });
            Wait(0.8);
        }
        Do(() => report["managersSeen"] = seen.ToArray());
    }

    /// <summary>
    /// Plan 2054: a real click on SystemHeat's body drop-down in its canvas window (the caption opens the list; an option, not the current one, is
    /// picked). The caption must show the picked body, the list must close, and the window's readouts must change (the mod's handler ran).
    /// Writes <c>bodySelector</c> into the report and screenshots the open list (<c>ugui-systemheat-body-open.png</c>) and the result.
    /// </summary>
    private void CheckSystemHeatBodySelector(Periapsis.ModHost.Native.NativeModuleProvider provider, ExternalGuiWindow w, Dictionary<string, object?> report, List<string> problems)
    {
        ExternalGuiWindow? Current() => provider.GuiWindows().FirstOrDefault(x => x.Owner == w.Owner);
        var caption = w.Elements.FirstOrDefault(e => e.Kind == ExternalGuiKind.Button && e.Text.EndsWith("▼", System.StringComparison.Ordinal));
        var result = new Dictionary<string, object?>();
        report["bodySelector"] = result;
        if (caption is null)
        {
            problems.Add("the SystemHeat body drop-down's caption is not drawn");
            return;
        }
        var textsBefore = w.Elements.Select(e => e.Text).ToArray();
        var shownBefore = caption.Text;
        result["captionBefore"] = shownBefore;
        provider.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Click, caption.Key));
        provider.GuiPass();
        var opened = Current();
        var options = opened?.Elements.Where(e => e.Kind == ExternalGuiKind.Button && e.Key.StartsWith(caption.Key + "#", System.StringComparison.Ordinal)).ToList() ?? new();
        result["optionsOpened"] = options.Count;
        Shot("ugui-systemheat-body-open.png");
        var pick = options.FirstOrDefault(o => o.Text + " ▼" != shownBefore);
        if (pick is null)
        {
            problems.Add($"the SystemHeat body list did not open (caption '{shownBefore}', {options.Count} options)");
            return;
        }
        provider.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Click, pick.Key));
        provider.GuiPass();
        var after = Current();
        var captionAfter = after?.Elements.FirstOrDefault(e => e.Key == caption.Key)?.Text ?? "";
        var stillOpen = after?.Elements.Any(e => e.Key.StartsWith(caption.Key + "#", System.StringComparison.Ordinal)) ?? true;
        var changed = after is null ? 0 : after.Elements.Select(e => e.Text).Where((t, i) => i >= textsBefore.Length || t != textsBefore[i]).Count();
        result["picked"] = pick.Text;
        result["captionAfter"] = captionAfter;
        result["listClosed"] = !stillOpen;
        result["readoutsChanged"] = changed;
        Shot("ugui-systemheat-body.png");
        Check(captionAfter == pick.Text + " ▼", $"a click on '{pick.Text}' must show it on the body drop-down (caption '{captionAfter}')");
        if (captionAfter != pick.Text + " ▼")
            problems.Add($"the body drop-down shows '{captionAfter}' after a click on '{pick.Text}'");
        if (stillOpen)
            problems.Add("the body list stays open after an option is picked");
        if (changed == 0)
            problems.Add($"the SystemHeat window's readouts did not change after the body became '{pick.Text}' (the mod's handler did not run)");
    }

    /// <summary>The window model's title strip (the height a canvas window's title takes above its elements, <c>GuiRecorder</c>'s top).</summary>
    private const double UguiTitleStrip = 24;

    /// <summary>
    /// Docs 2026-ugui-panel-size, <c>editor-part-mods -mods-ugui-panels</c> (native layer on, the mods named in <c>PERIAPSIS_MODHOST_NATIVE_MODS</c>): every
    /// mod toolbar button is pressed in the editor, each canvas window it opens is measured and the button pressed again to close it. A canvas window's
    /// panel is the window less its title strip; its content is the elements that start inside the panel's width, from its left edge to the lowest
    /// bottom. Elements that start past the panel's right edge (a prefab overhang, as SystemHeat's title) are counted as overhang, not content. SystemHeat's
    /// toolbar window must be its panel: width within 8 and height within 12 of its content (<c>ugui-systemheat.png</c> shows it). Other mods are listed
    /// with their ratio; a ratio above 1.5 is marked HUGE. Writes <c>uguiPanels</c> into the report.
    /// </summary>
    private void AddUguiPanelsScript()
    {
        var report = new Dictionary<string, object?>();
        _report["uguiPanels"] = report;
        var rows = new List<string>();
        var buttons = new List<ExternalToolbarButton>();
        var index = 0;
        var phase = 0;
        var waits = 0;
        var systemHeatChecked = false;
        var problems = new List<string>();
        Wait(3.0);
        Do(() =>
        {
            var provider = NativeProvider;
            Check(provider is not null, "the native mod layer must be on (PERIAPSIS_MODHOST_NATIVE=1)");
            buttons = provider?.ToolbarButtons().ToList() ?? new();
            Check(buttons.Count > 0, "a mod toolbar button must be up in the editor");
            report["buttons"] = buttons.Select(b => b.Owner).ToArray();
        });
        for (var step = 0; step < 900; step++)
        {
            Do(() =>
            {
                var provider = NativeProvider;
                if (provider is null || index >= buttons.Count)
                    return;
                var button = buttons[index];
                if (phase == 0)
                {
                    provider.ToolbarPress(button.Key);
                    phase = 1;
                    waits = 0;
                    return;
                }
                if (++waits < (phase == 1 ? 12 : 5))
                    return;
                if (phase == 2)
                {
                    index++;
                    phase = 0;
                    return;
                }
                // Phase 1: the window the press opened is measured; the press is then made again to close it.
                provider.GuiPass();
                foreach (var w in provider.GuiWindows().Where(w => !w.Screen && w.Owner.StartsWith("Canvas:", System.StringComparison.Ordinal)))
                {
                    var panelW = w.Width;
                    var panelH = w.Height - UguiTitleStrip;
                    var inside = w.Elements.Where(e => e.X < panelW - 0.5).ToList();
                    if (inside.Count == 0)
                    {
                        rows.Add($"{button.Owner} | {w.Owner} '{w.Title}' | panel {panelW:F0}x{panelH:F0}, no content inside it");
                        continue;
                    }
                    var contentW = inside.Max(e => e.X + e.Width);
                    var contentH = inside.Max(e => e.Y + e.Height) - UguiTitleStrip;
                    var overhang = w.Elements.Count(e => e.X >= panelW - 0.5);
                    var ratioW = panelW / Math.Max(1.0, contentW);
                    var ratioH = panelH / Math.Max(1.0, contentH);
                    var huge = ratioW > 1.5 || ratioH > 1.5 ? " HUGE" : "";
                    rows.Add($"{button.Owner} | {w.Owner} '{w.Title}' | panel {panelW:F0}x{panelH:F0}, content {contentW:F0}x{contentH:F0}, "
                        + $"ratio {ratioW:F2} x {ratioH:F2}, {overhang} past the right edge{huge}");
                    if (w.Owner.Contains("DBS", System.StringComparison.Ordinal))
                    {
                        CheckDbsWindow(w, panelW, problems);
                        Shot("ugui-dbs.png");
                    }
                    CheckCanvasWindow(w, button.Owner, Editor.TopBar.GetViewport().GetVisibleRect().Size, TopBarBottom(Editor.TopBar), problems);
                    if (w.Owner.Contains("SystemHeat", System.StringComparison.Ordinal) && !systemHeatChecked)
                    {
                        systemHeatChecked = true;
                        // The Body drop-down of the prefab runs 7 past its column (x 75 + 132 = 207 in a 200 panel): the content is measured to it, 8 allowed.
                        Check(Math.Abs(panelW - contentW) <= 8.0, $"SystemHeat window width {panelW:F0} against its content {contentW:F0}");
                        Check(Math.Abs(panelH - contentH) <= 12.0, $"SystemHeat window height {panelH:F0} against its content {contentH:F0}");
                        Shot("ugui-systemheat.png");
                        // Plan 2054: the window's controls and the canvas objects under the root, for the body selector.
                        report["systemHeatElements"] = w.Elements.Select((e, i) => $"{i} {e.Kind} [{e.Key}] '{e.Text.Replace("\n", " ")}' "
                            + $"choices={e.Choices.Count} v={e.Value} at {e.X:F0},{e.Y:F0} {e.Width:F0}x{e.Height:F0}{(e.Enabled ? "" : " disabled")}").ToArray();
                        CheckSystemHeatBodySelector(provider, w, report, problems);
                    }
                }
                provider.ToolbarPress(button.Key);
                phase = 2;
                waits = 0;
            });
            Wait(0.1);
        }
        Do(() =>
        {
            var provider = NativeProvider;
            report["windows"] = rows.ToArray();
            report["systemHeatChecked"] = systemHeatChecked;
            report["uguiProblems"] = problems.ToArray();
            report["modExceptions"] = provider?.Digest.Total ?? -1;
            report["exceptionGroups"] = provider?.Digest.Groups.Select(g => $"x{g.Count} {g.Type} at {g.Site}").ToArray();
            Check(systemHeatChecked, "SystemHeat's toolbar window must open from its button in the editor");
            Check(problems.Count == 0, $"canvas windows must lie on the screen, clear of the top bar and hold their text: {string.Join("; ", problems)}");
        });
    }

    /// <summary>
    /// Plan 2033: a canvas window opened from a toolbar button, as the player sees it. The window lies inside the screen; it does not cover the editor's top
    /// bar (a mod places its window beside its rail button, never over the title bar); every text fits the width it is drawn in (the head's font measure,
    /// a toggle's box included); and every label lies inside the window (SystemHeat's title). Each failure is recorded in <paramref name="problems"/>.
    /// </summary>
    /// <summary>
    /// Plan 2033: the bottom of the editor's title bar on the screen. The bar's own control is full rect (its panel of buttons is the part that is drawn):
    /// the bottom of its visible children that are shorter than half the screen.
    /// </summary>
    private static float TopBarBottom(Control bar)
    {
        var bottom = 0f;
        var half = bar.GetViewport().GetVisibleRect().Size.Y * 0.5f;
        foreach (var child in bar.GetChildren().OfType<Control>())
            if (child.Visible && child.Size.Y < half)
                bottom = System.Math.Max(bottom, (float)child.GetGlobalRect().End.Y);
        return bottom;
    }

    /// <summary>
    /// Plan 2042: the DBS Systems Monitor (its uGUI prefab, the editor window) lays out without collisions: no label wraps onto a second line (a wrapped
    /// label runs into the row below it and its slider), and the heading bars of the power and vessel sections run to the panel's right edge (the 320 panel's
    /// column was 200 wide, so its bars ended 120 short). Each failure is recorded in <paramref name="problems"/>.
    /// </summary>
    private static void CheckDbsWindow(ExternalGuiWindow w, double panelW, List<string> problems)
    {
        const string name = "DBS Systems Monitor";
        foreach (var e in w.Elements.Where(e => e.Kind == ExternalGuiKind.Label && (e.Text ?? "").Contains('\n')))
        {
            var one = e.Text.Replace("\n", " ");
            var size = e.FontSize > 0 ? e.FontSize : 12;
            var measured = NativeModuleProvider.TextMeasure is { } m ? m(one, size) : one.Length * size * 0.55;
            problems.Add($"{name}: '{one}' wraps onto {e.Text.Split('\n').Length} lines (measures {measured:F0} in a {e.Width:F0} wide label)");
        }
        foreach (var heading in w.Elements.Where(e => e.Kind == ExternalGuiKind.Label && (e.Text == "Power" || e.Text == "Vessel Situation")))
        {
            var bar = w.Elements.Where(e => e.Kind == ExternalGuiKind.Texture && e.Width >= 20f && Math.Abs(e.Y - heading.Y) < 3f).ToList();
            if (bar.Count == 0)
            {
                problems.Add($"{name}: no heading bar under '{heading.Text}'");
                continue;
            }
            var right = bar.Max(b => b.X + b.Width);
            if (right < panelW - 4f)
                problems.Add($"{name}: '{heading.Text}' bar ends at {right:F0} of the {panelW:F0} panel");
        }
    }

    private static void CheckCanvasWindow(ExternalGuiWindow w, string owner, Vector2 screen, float topBarBottom, List<string> problems)
    {
        var name = $"{owner} '{w.Title}'";
        if (w.X < -0.5f || w.Y < -0.5f || w.X + w.Width > screen.X + 0.5f || w.Y + w.Height > screen.Y + 0.5f)
            problems.Add($"{name}: window {w.X:F0},{w.Y:F0} {w.Width:F0}x{w.Height:F0} lies outside the {screen.X:F0}x{screen.Y:F0} screen");
        if (w.Y < topBarBottom - 0.5f && w.Y + w.Height > 0f)
            problems.Add($"{name}: window covers the editor's top bar (top {w.Y:F0}, bar to {topBarBottom:F0})");
        foreach (var e in w.Elements)
        {
            if (string.IsNullOrEmpty(e.Text) || e.Kind is not (ExternalGuiKind.Label or ExternalGuiKind.Button or ExternalGuiKind.Toggle))
                continue;
            var size = e.FontSize > 0 ? e.FontSize : 12;
            var lead = e.Kind == ExternalGuiKind.Toggle ? 18.0 : 0.0;
            var measured = e.Text.Split('\n').Max(line => NativeModuleProvider.TextMeasure is { } m ? m(line, size) : line.Length * size * 0.55);
            if (lead + measured > e.Width - 4.0 + 0.5)
                problems.Add($"{name}: '{e.Text}' measures {lead + measured:F0} in a {e.Width:F0} wide {e.Kind}");
            if (e.Kind == ExternalGuiKind.Label && e.X + e.Width > w.Width + 0.5f)
                problems.Add($"{name}: label '{e.Text}' lies past the window's right edge ({e.X + e.Width:F0} of {w.Width:F0})");
        }
    }
}
