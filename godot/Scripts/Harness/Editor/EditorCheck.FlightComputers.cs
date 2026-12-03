// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1642, <c>editor-part-mods -mods-flight-computers</c> (native mod layer on, <c>PERIAPSIS_MODHOST_NATIVE_MODS</c> naming the autopilot mod, the
/// flight engineer, the alarm clock and their helper folders): the flight engineer's build overlay in the assembly building (<c>editor-ker.png</c>); the
/// Kerbal X launched, the autopilot's main menu and its orbit readout opened from its toolbar button with the flight engineer's readouts beside them
/// (<c>flight-mechjeb-ker.png</c>); the alarm clock's window opened from its button (<c>flight-kac.png</c>). Every mod exception is a failure.
/// </summary>
public sealed partial class EditorCheck
{
    private static Periapsis.ModHost.Native.NativeModuleProvider? NativeProvider => ExternalModules.Provider as Periapsis.ModHost.Native.NativeModuleProvider;

    /// <summary>The windows of a provider (not the screen-level ones), as report lines.</summary>
    private static string[] WindowLines(Periapsis.ModHost.Native.NativeModuleProvider? provider) =>
        provider?.GuiWindows().Where(w => !w.Screen).Select(w => $"{w.Owner} '{w.Title}' {w.Width:F0}x{w.Height:F0} {w.Elements.Count} elements").ToArray() ?? System.Array.Empty<string>();

    /// <summary>The autopilot cores of the layer's vessels and the state its toolbar button waits for (the mod's own members).</summary>
    private static string[] AutopilotCores() =>
        NativeProvider?.ModuleStates("MechJebCore", "running", "_ready", "ShowGui").ToArray() ?? System.Array.Empty<string>();

    /// <summary>
    /// Closes the helpers' first-run notices (the toolbar wrapper's introduction, the click-through blocker's focus choice) through their own buttons, so
    /// the pictures show the mods' working windows. Returns how many were closed.
    /// </summary>
    private static int CloseFirstRunNotices()
    {
        var provider = NativeProvider;
        if (provider is null)
            return 0;
        var closed = 0;
        for (var round = 0; round < 4; round++)
        {
            var notice = provider.GuiWindows().FirstOrDefault(w => w.Owner is "ToolbarControl_NS.IntroWindowClass" or "ClickThroughFix.OneTimePopup");
            var button = notice?.Elements.FirstOrDefault(e => e.Kind == ExternalGuiKind.Button && (e.Text == "OK" || e.Text.StartsWith("Cancel", System.StringComparison.Ordinal)));
            if (button is null)
                break;
            provider.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Click, button.Key));
            closed++;
        }
        return closed;
    }

    private void AddFlightComputersScript()
    {
        var report = new Dictionary<string, object?>();
        _report["flightComputers"] = report;
        Do(() => Check(Editor.LoadFile(System.IO.Path.Combine(_installPath, "Ships", "VAB", "Kerbal X.craft")), "the Kerbal X must load into the editor"));
        Wait(1.5);
        Do(() =>
        {
            var provider = NativeProvider;
            Check(provider is not null, "the native mod layer must be on (PERIAPSIS_MODHOST_NATIVE=1)");
            report["noticesClosedInEditor"] = CloseFirstRunNotices();
            var buttons = provider?.ToolbarButtons().Select(b => b.Owner).ToArray() ?? System.Array.Empty<string>();
            report["editorButtons"] = buttons;
            // Plan 2023: the mod windows with no size in the editor (the head does not draw them; their frame was the blue dot at the corner (4, 4)).
            report["zeroSizeWindowsEditor"] = provider?.GuiWindows().Where(w => !w.Screen && (w.Width <= 0 || w.Height <= 0))
                .Select(w => $"{w.Owner}|{w.Title}|{w.X:F0},{w.Y:F0} {w.Width:F0}x{w.Height:F0}").ToArray();
            // ... and the elements with no size (a frame of one draws the dot), per window, at the editor's start.
            report["zeroSizeElementsEditor"] = provider?.GuiWindows().SelectMany(w => w.Elements.Where(e => e.Width <= 0 || e.Height <= 0)
                .Select(e => $"{w.Owner}|{w.Title}|{w.X:F0},{w.Y:F0}: {e.Kind} '{e.Text}' at {e.X:F0},{e.Y:F0} {e.Width:F0}x{e.Height:F0}")).ToArray();
            var ker = provider?.ToolbarButtons().FirstOrDefault(b => b.Owner == "KerbalEngineer.Editor.BuildAppLauncher");
            Check(ker is not null, "the flight engineer's editor button is up: " + string.Join(", ", buttons));
            if (ker is not null)
                provider!.ToolbarPress(ker.Key);
        });
        Wait(1.0);
        Do(() =>
        {
            var lines = WindowLines(NativeProvider);
            report["editorWindows"] = lines;
            Check(lines.Any(l => l.StartsWith("KerbalEngineer.Editor.BuildAdvanced", System.StringComparison.Ordinal)), "the build engineer's window is drawn: " + string.Join(" | ", lines));
            Check(lines.Any(l => l.StartsWith("KerbalEngineer.Editor.BuildOverlayVessel", System.StringComparison.Ordinal)), "the build overlay is drawn");
            report["kerStagesEditor"] = NativeProvider?.DumpEngineerStages().ToArray(); // plan 1825: the flight engineer's stages in the editor
            report["editorShipParts"] = NativeProvider?.DumpEditorShipParts().ToArray(); // plan 1825: the same parts as the editor's simulation has them
            Shot("editor-ker.png");
            Editor.Scene.Camera.ClearFreeView();
            Editor.TopBar.LaunchButton!.EmitSignal(BaseButton.SignalName.Pressed);
        });
        Add(() => Flight is { HubActive: false } && Flight.Session!.VesselCount >= 1 && _stepSeconds > 4.0);
        Do(() =>
        {
            var provider = NativeProvider;
            report["windowsSeenAtFlightStart"] = provider?.WindowsSeen().Append("passes " + provider.GuiPasses).ToArray();
            report["partsAtFlightStart"] = provider?.DumpActiveVesselParts().ToArray(); // plan 1823: the stage, the attach nodes and the decouplers KER's simulation reads
            report["kerStagesFlightStart"] = provider?.DumpEngineerStages().ToArray(); // plan 1825: the flight engineer's stages as the flight starts
            report["noticesClosedAtFlightStart"] = CloseFirstRunNotices(); // plan 1680: a first-run notice over the screen held the menu's first press
            var buttons = provider?.ToolbarButtons().Select(b => b.Owner).ToArray() ?? System.Array.Empty<string>();
            report["flightButtons"] = buttons;
            report["autopilotCores"] = AutopilotCores();
            var mj = provider?.ToolbarButtons().FirstOrDefault(b => b.Owner == "MuMech.MechJebModuleMenu");
            Check(mj is not null, "the autopilot's button is up: " + string.Join(", ", buttons));
            // The menu may already be up when the flight starts (the mod keeps its window state; seen in 2 of 6 runs): then the press closes it first,
            // and a second press below opens it.
            var before = provider?.ModuleStates("MechJebCore", "_unorderedComputerModules", "MechJebModuleMenu", "windowStat").ToArray() ?? System.Array.Empty<string>();
            report["autopilotMenuBeforePress"] = before;
            report["autopilotMenuWasUp"] = before.Any(l => l.Contains("NORMAL", System.StringComparison.Ordinal) || l.Contains("OPENING", System.StringComparison.Ordinal));
            if (mj is not null)
                provider!.ToolbarPress(mj.Key);
            report["autopilotMenuAtPress"] = provider?.ModuleStates("MechJebCore", "_unorderedComputerModules", "MechJebModuleMenu", "windowStat", "windowProgr").ToArray();
        });
        Wait(0.8);
        Do(() =>
        {
            var provider = NativeProvider;
            // The menu's state is the mod's own, saved beside it mid-animation (a reused copy can start it CLOSING or NORMAL with the button off): press
            // again only when the menu is not opening now.
            var state = provider?.ModuleStates("MechJebCore", "_unorderedComputerModules", "MechJebModuleMenu", "windowStat").ToArray() ?? System.Array.Empty<string>();
            report["autopilotMenuAt0.8s"] = state;
            if (!state.Any(l => l.Contains("NORMAL", System.StringComparison.Ordinal) || l.Contains("OPENING", System.StringComparison.Ordinal))
                && provider?.ToolbarButtons().FirstOrDefault(b => b.Owner == "MuMech.MechJebModuleMenu") is { } again)
            {
                report["autopilotMenuSecondPress"] = true;
                provider.ToolbarPress(again.Key);
            }
        });
        Wait(0.3);
        Do(() => report["autopilotMenuAfter0.3s"] = NativeProvider?.ModuleStates("MechJebCore", "_unorderedComputerModules", "MechJebModuleMenu", "windowStat", "windowProgr").ToArray());
        Wait(1.5);
        Do(() =>
        {
            var provider = NativeProvider;
            report["autopilotMenu"] = provider?.ModuleStates("MechJebCore", "_unorderedComputerModules", "MechJebModuleMenu", "windowStat", "windowProgr", "Enabled").ToArray();
            report["autopilotCoresAfterPress"] = AutopilotCores();
            report["buttonsAfterPress"] = provider?.ToolbarButtons().Select(b => $"{b.Owner} on={b.On}").ToArray();
            var menu = provider?.GuiWindows().FirstOrDefault(w => w.Owner == "MuMech.MechJebCore" && w.Title.StartsWith("MechJeb ", System.StringComparison.Ordinal));
            Check(menu is not null, "the autopilot's main menu opened: " + string.Join(" | ", WindowLines(provider)));
            var entry = menu?.Elements.FirstOrDefault(e => e.Text == "Orbit Info");
            Check(entry is not null, "the menu lists Orbit Info");
            if (entry is not null)
            {
                // Plan 1684: the "lost first click" of plan 1680 was the readout already open: the mod keeps a window's on state in its own settings
                // beside it (a copy used by an earlier run starts with it on; its menu entry is a toggle with value 1), and the click turned it off. Each
                // click toggles it, answered in the same input (no retry): if it is open, close and open it again; if not, open it.
                bool Open() => WindowLines(NativeProvider).Any(l => l.Contains("'Orbit Info'", System.StringComparison.Ordinal));
                var wasOpen = Open();
                report["orbitInfoEntry"] = $"{entry.Kind} value={entry.Value} open={wasOpen}";
                Check(entry.Kind != ExternalGuiKind.Toggle || (entry.Value > 0.5f) == wasOpen, "the menu entry's toggle shows whether the readout is open");
                var clicks = new List<string>();
                for (var i = 0; i < (wasOpen ? 2 : 1); i++)
                {
                    var key = AutopilotMenu()?.Elements.FirstOrDefault(e => e.Text == "Orbit Info")?.Key;
                    if (key is null)
                        break;
                    var before = Open();
                    provider!.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Click, key));
                    clicks.Add($"open {before} -> {Open()} (taken {provider.LastInputTaken.Count}, dropped {provider.LastInputDropped.Count})");
                    Check(Open() != before, "a click on Orbit Info toggles the readout at once: " + clicks[^1]);
                }
                report["orbitInfoClicks"] = clicks.ToArray();
            }
        });
        Wait(1.0);
        Do(() =>
        {
            report["noticesClosedInFlight"] = CloseFirstRunNotices();
            NativeProvider?.GuiPass();
            report["kerStagesFlight"] = NativeProvider?.DumpEngineerStages().ToArray(); // plan 1825: the stages one second into the flight
            report["partsFlightOneSecond"] = NativeProvider?.DumpActiveVesselParts().ToArray(); // plan 1827: the flight parts (sets, lookups) after the first steps
            var lines = WindowLines(NativeProvider);
            report["flightWindows"] = lines;
            Check(lines.Any(l => l.Contains("'Orbit Info'", System.StringComparison.Ordinal)), "the orbit readout opened");
            Check(lines.Any(l => l.StartsWith("KerbalEngineer.Flight.DisplayStack", System.StringComparison.Ordinal)), "the flight engineer's readouts are drawn");
            Shot("flight-mechjeb-ker.png");
            // The alarm clock's button: the one whose press opens its flight window (it comes through the toolbar wrapper, so its owner is the wrapper's).
            var provider = NativeProvider!;
            foreach (var b in provider.ToolbarButtons())
            {
                provider.ToolbarPress(b.Key);
                provider.GuiPass();
                if (provider.GuiWindows().Any(w => w.Owner == "KerbalAlarmClock.KACFlight"))
                {
                    report["alarmButton"] = b.Key;
                    break;
                }
                provider.ToolbarPress(b.Key);
            }
        });
        Wait(1.0);
        Do(() =>
        {
            var provider = NativeProvider;
            var lines = WindowLines(provider);
            report["kacWindows"] = lines;
            Check(lines.Any(l => l.StartsWith("KerbalAlarmClock.KACFlight", System.StringComparison.Ordinal)), "the alarm clock's window opened: " + string.Join(" | ", lines));
            // Plan 2023: the alarm clock's window's controls (overlaps, clipped text, buttons drawn without their text), as the modwindow scenario checks FAR's.
            if (provider?.GuiWindows().FirstOrDefault(w => !w.Screen && w.Owner == "KerbalAlarmClock.KACFlight") is { } kac)
            {
                report["kacElements"] = GuiControlChecks.Dump(kac);
                var overlaps = GuiControlChecks.Overlaps(kac);
                var clipped = GuiControlChecks.ClippedText(kac);
                var blank = GuiControlChecks.BlankButtons(kac);
                report["kacOverlaps"] = overlaps;
                report["kacClipped"] = clipped;
                report["kacBlankButtons"] = blank;
                // Plan 2049: a label in a row, or a short label, that the layout broke across lines ("Alarm / List" in the alarm clock's header).
                var wrapped = GuiControlChecks.WrappedLabels(kac);
                report["kacWrappedLabels"] = wrapped;
                Check(wrapped.Count == 0, $"kac: no label in a row or a short label is wrapped across lines ({wrapped.Count}): " + string.Join("; ", wrapped.Take(4)));
                Check(overlaps.Count == 0, $"kac: no two sibling controls overlap ({overlaps.Count}): " + string.Join("; ", overlaps.Take(4)));
                Check(clipped.Count == 0, $"kac: no button's or toolbar choice's text is clipped ({clipped.Count}): " + string.Join("; ", clipped.Take(4)));
                Check(blank.Count == 0, $"kac: every button or button-styled toggle with a key draws its text or picture ({blank.Count} blank): " + string.Join("; ", blank.Take(4)));
            }
            report["modExceptions"] = provider?.Digest.Total ?? -1;
            report["exceptionGroups"] = provider?.Digest.Groups.Select(g => $"x{g.Count} {g.Type} at {g.Site}").ToArray();
            report["modLoggedExceptions"] = provider?.ModLoggedExceptions.Total ?? -1; // plan 1936: the mods' own caught-and-logged exceptions
            Check(provider is { Digest.Total: 0, ModLoggedExceptions.Total: 0 }, "no mod exception: " + provider?.Digest.Total + " logged by a mod: " + provider?.ModLoggedExceptions.Total);
            Shot("flight-kac.png");
        });
        // Plan 2052: the alarm clock's "+" toggle opens its add-alarm window (a window of the same mod); that window's controls get the same checks.
        Wait(1.0);
        Do(() =>
        {
            var provider = NativeProvider;
            var main = provider?.GuiWindows().FirstOrDefault(w => !w.Screen && w.Owner == "KerbalAlarmClock.KACFlight");
            var plus = main?.Elements.FirstOrDefault(e => e.Kind == ExternalGuiKind.Toggle && e.Text.Trim() == "+" && e.Enabled && e.Key.Length > 0);
            report["kacPlusKey"] = plus?.Key ?? "";
            Check(plus is not null, "kac: the \"+\" toggle is in the alarm clock's window");
            if (provider is null || plus is null)
                return;
            provider.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Click, plus.Key));
            provider.GuiPass();
        });
        // The head draws the new window on its next frame: the window's controls are read one second after the press.
        Wait(1.0);
        Do(() =>
        {
            var provider = NativeProvider;
            // A window is compared by its id: the model's list is rebuilt each call, so the main window's object is not the same one.
            var main = provider?.GuiWindows().FirstOrDefault(w => !w.Screen && w.Owner == "KerbalAlarmClock.KACFlight");
            var added = provider?.GuiWindows().Where(w => !w.Screen && w.Owner.StartsWith("KerbalAlarmClock", System.StringComparison.Ordinal)
                && (main is null || w.Id != main.Id)).ToList() ?? new List<ExternalGuiWindow>();
            report["kacAddWindows"] = WindowLines(provider).Where(l => l.StartsWith("KerbalAlarmClock", System.StringComparison.Ordinal)).ToArray();
            Check(added.Count > 0, "kac: the \"+\" toggle opened a second window of the alarm clock");
            var addWindow = added.FirstOrDefault();
            if (addWindow is not null)
            {
                report["kacAddElements"] = GuiControlChecks.Dump(addWindow);
                var overlaps = GuiControlChecks.Overlaps(addWindow);
                var pictureText = GuiControlChecks.PictureTextOverlaps(addWindow);
                var clipped = GuiControlChecks.ClippedText(addWindow);
                var blank = GuiControlChecks.BlankButtons(addWindow);
                report["kacAddOverlaps"] = overlaps;
                report["kacAddPictureText"] = pictureText;
                report["kacAddClipped"] = clipped;
                report["kacAddBlankButtons"] = blank;
                Check(pictureText.Count == 0, $"kac add: no picture or picture-drawn text overlaps its own text or a neighbour ({pictureText.Count}): " + string.Join("; ", pictureText.Take(4)));
                Check(overlaps.Count == 0, $"kac add: no two sibling controls overlap ({overlaps.Count}): " + string.Join("; ", overlaps.Take(4)));
                Check(clipped.Count == 0, $"kac add: no button's or toolbar choice's text is clipped ({clipped.Count}): " + string.Join("; ", clipped.Take(4)));
                Check(blank.Count == 0, $"kac add: every button or button-styled toggle with a key draws its text or picture ({blank.Count} blank): " + string.Join("; ", blank.Take(4)));
            }
            Shot("flight-kac-add.png");
        });
        var autopilot = FlowCheckInput.Arg(OS.GetCmdlineUserArgs(), "-mods-autopilot");
        if (autopilot == "ascent")
            AddAutopilotAscentScript(report);
        else if (autopilot is not null)
            AddAutopilotFlightScript(report);
    }

    /// <summary>The body rates of the controlled vessel (rad/s) as a report string.</summary>
    private string Rates() => Flight?.Session is { } s
        ? System.FormattableString.Invariant($"{s.AngularVelocity.X:F3},{s.AngularVelocity.Y:F3},{s.AngularVelocity.Z:F3} |w|={s.AngularVelocity.Magnitude:F3} landed={s.IsLanded} assist={s.StabilityAssistEnabled} dynamics={s.AttitudeDynamicsActive} stage={s.CurrentStage} throttle={s.CurrentControls.Throttle:F2}")
        : "";

    /// <summary>The autopilot attitude controller's own error to its target, degrees (its <c>attitudeError</c>), as "err=&lt;degrees&gt;".</summary>
    private static string AttitudeError()
    {
        var line = NativeProvider?.ModuleStates("MechJebCore", "_unorderedComputerModules", "MechJebModuleAttitudeController", "attitudeError").FirstOrDefault(l => l.Contains("Kerbal X", System.StringComparison.Ordinal)) ?? "";
        var at = line.IndexOf("attitudeError=", System.StringComparison.Ordinal);
        return at < 0 ? "err=?" : "err=" + line[(at + "attitudeError=".Length)..].Split(' ')[0];
    }

    private static double ErrorDegrees(string? sample) =>
        sample is not null && sample.StartsWith("err=", System.StringComparison.Ordinal)
        && double.TryParse(sample[4..].Split(' ')[0].Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : double.NaN;

    private static Periapsis.Sim.World.ExternalGuiWindow? AutopilotMenu() =>
        NativeProvider?.GuiWindows().FirstOrDefault(w => w.Owner == "MuMech.MechJebCore" && w.Title.StartsWith("MechJeb ", System.StringComparison.Ordinal));

    /// <summary>
    /// Plan 1680, <c>-mods-autopilot</c> after <c>-mods-flight-computers</c>: the autopilot flies the craft. The Kerbal X is launched (full throttle, stage),
    /// stability assist off; after 4 s the autopilot's attitude window is set to the orbit normal (about 90 degrees from the nose: a launch goes up, the
    /// normal is square to the orbit). The autopilot's own attitude error must fall through our controls (a wrong sign on an axis turns the craft away and
    /// the error grows): sampled each second for 20 s. <c>flight-autopilot.png</c>.
    /// </summary>
    private void AddAutopilotFlightScript(Dictionary<string, object?> report)
    {
        var errors = new List<string>();
        Do(() =>
        {
            var s = Flight!.Session!;
            s.StabilityAssistEnabled = false;
            s.SetControls(s.CurrentControls with { Throttle = 1.0, StageRequested = true });
            Flight.FlightKeys?.Reset();
        });
        Wait(4.0);
        Do(() =>
        {
            report["autopilotRatesBefore"] = Rates();
            // The alarm clock's search above pressed every button twice: the menu may be shut; open it again.
            if (AutopilotMenu() is null && NativeProvider!.ToolbarButtons().FirstOrDefault(b => b.Owner == "MuMech.MechJebModuleMenu") is { } mj)
                NativeProvider.ToolbarPress(mj.Key);
        });
        Wait(1.5);
        Do(() =>
        {
            var provider = NativeProvider!;
            var menu = AutopilotMenu();
            var entry = menu?.Elements.FirstOrDefault(e => e.Text.Contains("Smart A.S.S", System.StringComparison.Ordinal));
            report["autopilotMenuEntries"] = menu?.Elements.Where(e => e.Kind == ExternalGuiKind.Button).Select(e => e.Text).ToArray();
            Check(entry is not null, "the menu lists the attitude window");
            if (entry is not null)
                provider.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Click, entry.Key));
        });
        Wait(0.6);
        Do(() =>
        {
            var provider = NativeProvider!;
            provider.GuiPass();
            var window = provider.GuiWindows().FirstOrDefault(w => w.Title.Contains("Smart A.S.S", System.StringComparison.Ordinal));
            report["attitudeWindowButtons"] = window?.Elements.Where(e => e.Kind == ExternalGuiKind.Button).Select(e => e.Text.Replace("\n", " ")).ToArray();
            var normal = window?.Elements.FirstOrDefault(e => e.Kind == ExternalGuiKind.Button && e.Text.Replace("\n", " ") == "NML +");
            Check(normal is not null, "the attitude window has the orbit normal: " + string.Join(" | ", WindowLines(provider)));
            if (normal is not null)
                provider.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Click, normal.Key));
            report["autopilotStepsAtEngage"] = Flight!.Session!.ExternalAutopilotSteps;
        });
        for (var i = 0; i < 20; i++)
        {
            Wait(1.0);
            Do(() => errors.Add(AttitudeError() + " " + Rates() + " cmd=" + Flight!.Session!.ExternalAutopilot));
        }
        Do(() =>
        {
            var s = Flight!.Session!;
            report["autopilotErrors"] = errors.ToArray();
            report["flyByWireRuns"] = NativeProvider?.FlyByWireRuns;
            report["autopilotPasses"] = NativeProvider?.AutopilotPasses;
            report["attitudeControllerFields"] = NativeProvider?.DumpModuleItem("MechJebCore", "_unorderedComputerModules", "MechJebModuleAttitudeController").ToArray();
            report["autopilotSteps"] = s.ExternalAutopilotSteps;
            report["autopilotStage"] = s.CurrentStage;
            Check(s.ExternalAutopilotSteps > 0, "the autopilot commanded our controls");
            var first = ErrorDegrees(errors.FirstOrDefault());
            var last = ErrorDegrees(errors.LastOrDefault());
            report["autopilotErrorFirstLast"] = $"{first:F1} -> {last:F1}";
            // The hold turns slowly (it takes our scalar inertia for every axis and commands small rates; 88 to 67 degrees in 12 s when measured), so the
            // check is that it closes the error, not that it arrives.
            Check(last < first - 20.0, $"the autopilot turned the craft toward its target: error {first:F1} -> {last:F1} degrees");
            var provider = NativeProvider;
            report["modExceptionsAfterAutopilot"] = provider?.Digest.Total ?? -1;
            report["exceptionGroupsAfterAutopilot"] = provider?.Digest.Groups.Select(g => $"x{g.Count} {g.Type} at {g.Site}").ToArray();
            Shot("flight-autopilot.png");
        });
    }
}
