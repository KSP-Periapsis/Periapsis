// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.ModHost.Native;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 2012, the <c>modwindow</c> scenario (native mod layer on: <c>PERIAPSIS_MODHOST_NATIVE=1</c> with the mods named): at the main menu, Kerbal Changelog's window
/// (its own OnGUI, drawn by the menu's mod layer) is found; the wheel is pushed over its text view through the viewport as a player's hand does (the head's
/// <c>ExternalGuiLayer._GuiInput</c> path), and the window's position and the view's scroll are read before and after. Then KSPe's error box
/// (<c>KSPe.Common.Dialogs.ShowStopperErrorBox</c>, the "Houston, we have a Problem!" dialog) is shown with a long message by calling the mod's own method,
/// and its labels are measured against their rectangles. Arguments: <c>-out &lt;dir&gt;</c>, <c>-tag &lt;name&gt;</c> (names the pictures: <c>modwindow-&lt;tag&gt;-*.png</c>).
/// Writes <c>harness-modwindow-&lt;tag&gt;.json</c>. Exit 1 on a failed check.
/// </summary>
public sealed partial class ModWindowCheck : Node, IBootFlowCheck
{
    public const string Scenario = "modwindow";

    private const double Timeout = 420.0;
    private const string GameName = "Mod window harness game";
    private StartMenu? _menu;
    private bool _created;
    private int _frames;
    private const string ChangelogOwner = "ChangelogController";
    private const string ChangelogTitle = "Kerbal Changelog";
    private const string ErrorClass = "KSPe.Common.Dialogs.ShowStopperErrorBox";
    private const string ErrorTitle = "Houston";
    private const string ErrorAction = "close KSP and then fix the problem described above";

    // A long error, as TweakScale's FatalErrors produces it (several sentences, one line each, and a path that is long on its own).
    private const string LongMessage =
        "TweakScale could not read the part database of the install because the configuration file of a part names a module that is not installed, and " +
        "every part that uses that module would be scaled wrongly if the game went on. The game can still run, but the savegames can get corrupted.\n" +
        "Please reinstall TweakScale from a clean download and check the mods that changed in the last update first.\n" +
        // Plan 2023: the label is measured with the head's font now (narrower than the 0.6 em estimate), so the text is longer to stay taller than the window.
        "The part database is read again at every start, so a repair in the install folder takes effect the next time the game is opened. Check the install's " +
        "GameData folder for a copy of each mod that is listed twice, and remove the older one. The message is shown once per start of the game until the " +
        "problem is fixed, and it can be closed with the button below.";

    private BootFlow _flow = null!;
    private string _outDir = "";
    private string _tag = "run";
    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();
    private int _phase;
    private double _phaseSeconds;
    private double _total;
    private bool _done;
    private string _viewKey = "";
    private int _notches;

    // Plan 2022: the harness window (drawn through the stand-in's window path, as a mod's window is), its centring and its drag.
    private const string TestOwner = "Periapsis.Harness.ModWindowCheck";
    private const int TestId = 9101;
    private const string TestTitle = "Harness window";
    private const double DragDx = 120;
    private const double DragDy = 60;
    private bool _testOn;
    private bool _stepAdded;
    private (double X, double Y, double Width, double Height) _testRect;
    private (double X, double Y)? _testFirst;
    private (double X, double Y)? _dragStart;
    private (double X, double Y)? _dragAfter;
    private readonly Dictionary<string, Dictionary<string, object?>> _firstShown = new();
    private readonly List<Dictionary<string, object?>> _centred = new();
    // Plan 2036: the windows first observed over a head panel, and the window titles that are object names (both must stay empty).
    private readonly List<string> _firstOverlaps = new();
    private readonly HashSet<string> _rawTitles = new();

    public static ModWindowCheck? Create(BootFlow flow, string[] args)
    {
        var outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir();
        Directory.CreateDirectory(outDir);
        var tag = FlowCheckInput.Arg(args, "-tag");
        return new ModWindowCheck { _flow = flow, _outDir = outDir, _tag = string.IsNullOrWhiteSpace(tag) ? "run" : tag };
    }

    public void OnScreen(Control screen)
    {
        if (screen is StartMenu menu)
            _menu = menu;
    }

    public override void _Process(double delta)
    {
        if (_done)
            return;
        _total += delta;
        _phaseSeconds += delta;
        // A mod provider exists only once a game is loaded: the start menu makes one (as the hub scenario does) and the space centre shows the mods' windows.
        if (!_created)
        {
            if (_menu is not null && ++_frames >= 6)
            {
                _created = true;
                _menu.CreateGame(GameName);
            }
            return;
        }
        var provider = ExternalModules.Provider as NativeModuleProvider;
        var layer = _flow.Flight is { } flight ? flight.ModSceneHub?.Gui : _flow.ModMenuHost?.Gui;
        if (_total > Timeout)
        {
            _report["providerSet"] = provider is not null;
            _report["menuLayerSet"] = layer is not null;
            _report["windowsSeen"] = layer?.Windows.Select(x => $"{x.Owner}|{x.Title}|screen={x.Screen}").ToArray() ?? Array.Empty<string>();
            Fail($"timed out in phase {_phase}");
            Finish();
            return;
        }
        if (provider is null || layer is null)
            return;
        // Plan 2022: every window's first shown rectangle (the before and after positions), and the harness window's first observed rectangle per show.
        foreach (var shown in layer.Windows.Where(x => !x.Screen))
        {
            var key = $"{shown.Owner}|{shown.Id}|{shown.Title}";
            if (!_firstShown.ContainsKey(key))
            {
                _firstShown[key] = Describe(shown);
                // Plan 2036: a window first shown covers none of the head's panels (the space centre card here); the rule moves it off them.
                var reserved = ModReservedHud.Rects().Select(r => ((double)r.Position.X, (double)r.Position.Y, (double)r.Size.X, (double)r.Size.Y));
                _firstOverlaps.AddRange(GuiControlChecks.OverReserved(shown, reserved));
            }
            foreach (var raw in GuiControlChecks.RawTitles(new[] { shown }))
                _rawTitles.Add(raw);
        }
        if (_testFirst is null && FindTest(layer) is { } first)
            _testFirst = (first.X, first.Y);
        switch (_phase)
        {
            case 0: // the changelog window is up, then one second for the layout to settle
            {
                var w = FindChangelog(layer);
                if (w is null || _phaseSeconds < 1.0)
                    return;
                var view = ViewOf(w);
                _viewKey = view?.Key ?? "";
                _report["windowBefore"] = Describe(w);
                _report["viewBefore"] = view is null ? null : Scroll(view);
                Check(view is not null, "the changelog window has a scroll view");
                _flow.SaveShot(Path.Combine(_outDir, $"modwindow-{_tag}-changelog-before.png"));
                Next();
                return;
            }
            case 1: // the wheel, five notches down over the text view, as the player's hand does
            {
                var w = FindChangelog(layer);
                var view = w is null ? null : ViewOf(w);
                if (w is null || view is null)
                    return;
                var at = layer.GlobalPosition + new Vector2((float)(w.X + view.X + view.Width / 2), (float)(w.Y + view.Y + view.Height / 2));
                _report["wheelAt"] = $"{at.X:F0},{at.Y:F0}";
                // One notch every quarter second, as a wheel turned by a hand (the mod answers each notch in its next input pass).
                if (_notches >= 5)
                {
                    Next();
                    return;
                }
                if (_phaseSeconds < _notches * 0.25)
                    return;
                var viewport = GetViewport();
                viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.WheelDown, Pressed = true, Position = at, GlobalPosition = at });
                viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.WheelDown, Pressed = false, Position = at, GlobalPosition = at });
                _notches++;
                return;
            }
            case 2: // after the wheel: the window and the view
            {
                if (_phaseSeconds < 0.8)
                    return;
                var w = FindChangelog(layer);
                if (w is null)
                    return;
                var view = w.Elements.FirstOrDefault(e => e.Key == _viewKey);
                _report["windowAfter"] = Describe(w);
                _report["viewAfter"] = view is null ? null : Scroll(view);
                _report["notches"] = _notches;
                var before = (WindowBefore()?.X, WindowBefore()?.Y);
                Check(before.Item1 is not null && Math.Abs(before.Item1.Value - w.X) < 0.5 && Math.Abs(before.Item2!.Value - w.Y) < 0.5,
                    $"the wheel leaves the window where it was: {w.X:F0},{w.Y:F0} (was {before.Item1:F0},{before.Item2:F0})");
                Check(view is not null && view.ScrollY > 0, "the wheel scrolls the text view: " + (view?.ScrollY ?? -1));
                _flow.SaveShot(Path.Combine(_outDir, $"modwindow-{_tag}-changelog-after.png"));
                Next();
                return;
            }
            case 3: // KSPe's error box, with a long message, from the mod's own method
            {
                ShowErrorBox(provider);
                Next();
                return;
            }
            case 4: // the error box is drawn: its labels against their rectangles
            {
                if (_phaseSeconds < 1.0)
                    return;
                var box = layer.Windows.FirstOrDefault(x => !x.Screen && x.Title.Contains(ErrorTitle, StringComparison.Ordinal));
                if (box is null)
                    return;
                _report["errorBox"] = Describe(box);
                _report["errorElements"] = GuiControlChecks.Dump(box);
                MeasureLabels(box);
                // Plan 2014: the text starts at the window's inner top (below the title), and a window whose content is taller than it has a scroll view
                // over that content.
                var top = TextTop(box);
                var view = ErrorView(box);
                _report["errorTextTop"] = top is null ? null : Math.Round(top.Value, 1);
                _report["errorView"] = view is null ? null : Scroll(view);
                _report["fontStepPerSize"] = Math.Round(ThemeDB.FallbackFont.GetHeight(12) / 12, 3);
                Check(top is not null && top.Value >= WindowInnerTop - 0.5, $"the error text starts at the window's inner top, not above it: {top:F1} (inner top {WindowInnerTop})");
                Check(view is not null && view.ContentHeight > view.Height + 0.5, "the error window has a scroll view when its content is taller than the window");
                Check(view is not null && view.Y >= WindowInnerTop - 0.5 && view.Y + view.Height <= box.Height - 0.5,
                    $"the scroll view lies inside the frame below the title band: y {view?.Y:F1}, bottom {(view is null ? 0 : view.Y + view.Height):F1} (window {box.Height:F0})");
                // Plan 2034: the box shows every option its message names, and the message's scroll view ends above the buttons (the text stays above them).
                var buttons = box.Elements.Where(e => e.Kind == ExternalGuiKind.Button).ToList();
                _report["errorButtons"] = buttons.Select(b => $"{b.Text}@{b.X:F0},{b.Y:F0}").ToArray();
                Check(buttons.Any(b => b.Text == "OK") && buttons.Any(b => b.Text == "Cancel"),
                    "the error box shows every option its message names (OK and Cancel): " + string.Join(", ", buttons.Select(b => b.Text)));
                var buttonTop = buttons.Count == 0 ? box.Height : buttons.Min(b => b.Y);
                Check(view is null || view.Y + view.Height <= buttonTop + 0.5,
                    $"the message's scroll view ends above the buttons: view bottom {(view is null ? 0 : view.Y + view.Height):F1}, buttons from {buttonTop:F1}");
                CheckTitleStrips(layer.Windows.ToList());
                _flow.SaveShot(Path.Combine(_outDir, $"modwindow-{_tag}-error.png"));
                _notches = 0;
                Next();
                return;
            }
            case 5: // the wheel over the error box's text, five notches, as in phase 1
            {
                var box = FindError(layer);
                if (box is null)
                    return;
                var view = ErrorView(box);
                if (_phaseSeconds < 0.5 && _notches == 0)
                {
                    _errorBefore = (box.X, box.Y);
                    _errorTextTopBefore = TextTop(box);
                    return;
                }
                if (view is null || _notches >= 5)
                {
                    Next();
                    return;
                }
                if (_phaseSeconds < 0.5 + _notches * 0.25)
                    return;
                var at = layer.GlobalPosition + new Vector2((float)(box.X + view.X + view.Width / 2), (float)(box.Y + view.Y + view.Height / 2));
                var viewport = GetViewport();
                viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.WheelDown, Pressed = true, Position = at, GlobalPosition = at });
                viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.WheelDown, Pressed = false, Position = at, GlobalPosition = at });
                _notches++;
                return;
            }
            case 6: // after the wheel: the window stays where it was, the text moves by the scroll, and the picture is kept
            {
                if (_phaseSeconds < 0.8)
                    return;
                var box = FindError(layer);
                if (box is null)
                    return;
                var view = ErrorView(box);
                var textTop = TextTop(box);
                _report["errorBoxAfter"] = new Dictionary<string, object?> { ["x"] = Math.Round(box.X, 1), ["y"] = Math.Round(box.Y, 1) };
                _report["errorTextTopAfter"] = textTop is null ? null : Math.Round(textTop.Value, 1);
                _report["errorViewAfter"] = view is null ? null : Scroll(view);
                _report["errorTextTopBefore"] = _errorTextTopBefore is null ? null : Math.Round(_errorTextTopBefore.Value, 1);
                _report["notches"] = _notches;
                var windowKept = Math.Abs(_errorBefore.X - box.X) < 0.5 && Math.Abs(_errorBefore.Y - box.Y) < 0.5;
                Check(windowKept, $"the wheel leaves the error window where it was: {box.X:F0},{box.Y:F0} (was {_errorBefore.X:F0},{_errorBefore.Y:F0})");
                Check(view is not null && view.ScrollY > 0, "the wheel scrolls the error text: " + (view?.ScrollY ?? -1));
                Check(_errorTextTopBefore is not null && textTop is not null && Math.Abs((_errorTextTopBefore.Value - (view?.ScrollY ?? 0)) - textTop.Value) < 1.0,
                    $"the text moves by the scroll: {_errorTextTopBefore:F1} less {view?.ScrollY:F1} is {textTop:F1}");
                _flow.SaveShot(Path.Combine(_outDir, $"modwindow-{_tag}-error-scrolled.png"));
                Next();
                return;
            }
            case 7: // Plan 2022: a window a mod places at the top left (0,0, 320x240) through the stand-in's window path: it must open centred
            {
                ShowTestWindow(320, 240);
                Next();
                return;
            }
            case 8:
            {
                var w = FindTest(layer);
                if (w is null || _phaseSeconds < 0.8)
                    return;
                CheckCentred(w, "320x240", "centred-a");
                _testOn = false; // closed: no pass shows it, so its next show is a first show
                Next();
                return;
            }
            case 9:
            {
                if (_phaseSeconds < 0.5)
                    return;
                ShowTestWindow(520, 380); // the same window id at a second size, opened again at the top left
                Next();
                return;
            }
            case 10:
            {
                var w = FindTest(layer);
                if (w is null || _phaseSeconds < 0.8)
                    return;
                CheckCentred(w, "520x380", "centred-b");
                // Plan 2022: a press on the window's empty body (window-local 60,60) and a drag of 120,60 px, as the player's hand does.
                var local = new Vector2((float)(w.X + 60), (float)(w.Y + 60));
                _dragStart = (w.X, w.Y);
                var viewport = GetViewport();
                var global = layer.GlobalPosition + local;
                viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = local, GlobalPosition = global });
                Next();
                return;
            }
            case 11:
            {
                if (_phaseSeconds < 0.3)
                    return;
                var local = new Vector2((float)(_dragStart!.Value.X + 60), (float)(_dragStart.Value.Y + 60));
                var step = new Vector2(DragDx, DragDy);
                var viewport = GetViewport();
                viewport.PushInput(new InputEventMouseMotion { Position = local + step, GlobalPosition = layer.GlobalPosition + local + step, Relative = step });
                viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = local + step, GlobalPosition = layer.GlobalPosition + local + step });
                Next();
                return;
            }
            case 12:
            {
                var w = FindTest(layer);
                if (w is null || _phaseSeconds < 0.8)
                    return;
                var start = _dragStart!.Value;
                var moved = Math.Abs(w.X - (start.X + DragDx)) < 2.0 && Math.Abs(w.Y - (start.Y + DragDy)) < 2.0;
                Check(moved, $"the window moves with the drag: {w.X:F1},{w.Y:F1} (from {start.X:F1},{start.Y:F1}, dragged by {DragDx},{DragDy})");
                _dragAfter = (w.X, w.Y);
                Next();
                return;
            }
            case 13:
            {
                var w = FindTest(layer);
                if (w is null || _phaseSeconds < 1.0)
                    return;
                var after = _dragAfter!.Value;
                var stayed = Math.Abs(w.X - after.X) < 0.5 && Math.Abs(w.Y - after.Y) < 0.5;
                Check(stayed, $"a dragged window stays where it was dragged on the next frames: {w.X:F1},{w.Y:F1} (was {after.X:F1},{after.Y:F1})");
                _report["dragStart"] = new Dictionary<string, object?> { ["x"] = Math.Round(_dragStart!.Value.X, 1), ["y"] = Math.Round(_dragStart.Value.Y, 1) };
                _report["dragEnd"] = new Dictionary<string, object?> { ["x"] = Math.Round(w.X, 1), ["y"] = Math.Round(w.Y, 1) };
                _flow.SaveShot(Path.Combine(_outDir, $"modwindow-{_tag}-dragged.png"));
                Next();
                return;
            }
            case 14: // Plan 2023: FAR's debug options window, opened from FAR's toolbar button in the space centre
                if (_phaseSeconds < 0.5)
                    return;
                // Plan 2023: the mod windows with no size. The head does not draw them; their frame was the blue dot at the corner (4, 4).
                _report["zeroSizeWindows"] = layer.Windows.Where(x => !x.Screen && (x.Width <= 0 || x.Height <= 0))
                    .Select(x => $"{x.Owner}|{x.Title}|{x.X:F0},{x.Y:F0} {x.Width:F0}x{x.Height:F0}").ToArray();
                PressToolbar(provider, AeroDebugOwner);
                Next();
                return;
            case 15:
            {
                var far = layer.Windows.FirstOrDefault(x => !x.Screen && x.Title.Contains(FarDebugTitle, StringComparison.Ordinal));
                if (far is null)
                {
                    if (_phaseSeconds < 4.0)
                        return;
                    Fail("the FAR debug window did not open");
                    Next();
                    return;
                }
                if (_phaseSeconds < 1.5)
                    return;
                CheckWindowControls(far, "far");
                _flow.SaveShot(Path.Combine(_outDir, $"modwindow-{_tag}-far-debug.png"));
                Next();
                return;
            }
            case 16: // Plan 2036: FAR's window closes from its close X, and its rail button goes off with it (the mod's own callback runs).
            {
                if (_phaseSeconds < 0.5)
                    return;
                var far = layer.Windows.FirstOrDefault(x => !x.Screen && x.Title.Contains(FarDebugTitle, StringComparison.Ordinal));
                var button = provider.ToolbarButtons().FirstOrDefault(b => b.Owner.Equals(AeroDebugOwner, StringComparison.Ordinal));
                if (far is null || button is null)
                {
                    Fail("the FAR debug window and its button are needed for the close X check");
                    Next();
                    return;
                }
                var box = ExternalGuiLayer.CloseBox(far);
                _report["closeXBox"] = $"{box.Position.X:F0},{box.Position.Y:F0} {box.Size.X:F0}x{box.Size.Y:F0} in window {far.X:F0},{far.Y:F0} {far.Width:F0}x{far.Height:F0}";
                Check(button.On, "FAR's rail button is on while its window is open");
                Check(layer.Press(box.Position + box.Size / 2f), "the close X takes the press");
                Next();
                return;
            }
            case 17:
            {
                if (_phaseSeconds < 0.5)
                    return;
                var far = layer.Windows.FirstOrDefault(x => !x.Screen && x.Title.Contains(FarDebugTitle, StringComparison.Ordinal));
                var button = provider.ToolbarButtons().FirstOrDefault(b => b.Owner.Equals(AeroDebugOwner, StringComparison.Ordinal));
                Check(far is null, "the close X closes the window");
                Check(button is not null && !button.On, "FAR's rail button is off after the close X");
                _flow.SaveShot(Path.Combine(_outDir, $"modwindow-{_tag}-far-closed.png"));
                Next();
                return;
            }
            default:
                Finish();
                return;
        }
    }

    // Plan 2023: the windows the control checks run on (FAR's debug options, opened from its toolbar button in the space centre).
    private const string AeroDebugOwner = "FerramAerospaceResearch.FARDebugAndSettings";
    private const string FarDebugTitle = "FAR Debug Options";

    /// <summary>Plan 2023: presses the toolbar button of an owner and records the owners the toolbar shows (the JSON says which were there).</summary>
    private void PressToolbar(NativeModuleProvider provider, string owner)
    {
        var buttons = provider.ToolbarButtons();
        _report["toolbarOwners"] = buttons.Select(b => b.Owner).ToArray();
        var button = buttons.FirstOrDefault(b => b.Owner.Equals(owner, StringComparison.Ordinal));
        if (button is null)
        {
            Fail($"no toolbar button of {owner}");
            return;
        }
        provider.ToolbarPress(button.Key);
    }

    /// <summary>Plan 2023: a window's controls dumped to the JSON (<c>{tag}Elements</c>), and the control checks (<see cref="GuiControlChecks"/>).</summary>
    private void CheckWindowControls(ExternalGuiWindow w, string tag)
    {
        _report[tag + "Window"] = Describe(w);
        _report[tag + "Elements"] = GuiControlChecks.Dump(w);
        var overlaps = GuiControlChecks.Overlaps(w);
        _report[tag + "Overlaps"] = overlaps;
        Check(overlaps.Count == 0, $"{tag}: no two sibling controls overlap ({overlaps.Count}): " + string.Join("; ", overlaps.Take(4)));
        var clipped = GuiControlChecks.ClippedText(w);
        _report[tag + "Clipped"] = clipped;
        Check(clipped.Count == 0, $"{tag}: no button's or toolbar choice's text is clipped ({clipped.Count}): " + string.Join("; ", clipped.Take(4)));
        var blank = GuiControlChecks.BlankButtons(w);
        _report[tag + "BlankButtons"] = blank;
        Check(blank.Count == 0, $"{tag}: every button or button-styled toggle with a key draws its text or picture ({blank.Count} blank): " + string.Join("; ", blank.Take(4)));
        var titles = GuiControlChecks.TitleStripProblems(new[] { w });
        Check(titles.Count == 0, $"{tag}: no control starts above the title strip ({titles.Count}): " + string.Join("; ", titles.Take(4)));
    }

    /// <summary>Plan 2034: every titled window's controls start below its title strip (<see cref="GuiControlChecks.TitleStripProblems"/>), recorded in the JSON.</summary>
    private void CheckTitleStrips(List<ExternalGuiWindow> windows)
    {
        var problems = GuiControlChecks.TitleStripProblems(windows);
        _report["titleStripProblems"] = problems;
        Check(problems.Count == 0, $"no control of a titled window starts above its title strip ({problems.Count}): " + string.Join("; ", problems.Take(4)));
    }

    private void Next()
    {
        _phase++;
        _phaseSeconds = 0;
    }

    private (double? X, double? Y)? WindowBefore() => _report["windowBefore"] is Dictionary<string, object?> d ? ((double?)d["x"], (double?)d["y"]) : null;

    private ExternalGuiWindow? FindChangelog(ExternalGuiLayer layer) =>
        layer.Windows.FirstOrDefault(x => !x.Screen && x.Owner.EndsWith(ChangelogOwner, StringComparison.Ordinal) && x.Title.Contains(ChangelogTitle, StringComparison.Ordinal));

    /// <summary>Plan 2014: the error box (a window of KSPe's message box, by its title), or null.</summary>
    private static ExternalGuiWindow? FindError(ExternalGuiLayer layer) =>
        layer.Windows.FirstOrDefault(x => !x.Screen && x.Title.Contains(ErrorTitle, StringComparison.Ordinal));

    /// <summary>Plan 2014: the scroll view the stand-in puts over a window's content that is taller than the window, or null.</summary>
    private static ExternalGuiElement? ErrorView(ExternalGuiWindow w) =>
        w.Elements.FirstOrDefault(e => e.Kind == ExternalGuiKind.ScrollView && e.ClipIndex < 0 && e.Key.EndsWith(WindowScrollKeySuffix, StringComparison.Ordinal));

    /// <summary>Plan 2014: the key suffix the stand-in (GuiRecorder.WindowScrollKeySuffix, in its own assembly) gives a window's scroll view.</summary>
    private const string WindowScrollKeySuffix = "window-scroll";

    /// <summary>
    /// Plan 2014: the top of the first line of text in the window, in window coordinates, as the head draws it: a label's text is placed by its
    /// vertical alignment in its rectangle (top: 2 px in; middle: centred; bottom: 2 px above the bottom), the line step is the font's own height.
    /// </summary>
    private static double? TextTop(ExternalGuiWindow w)
    {
        double? top = null;
        foreach (var label in w.Elements)
        {
            if (label.Kind != ExternalGuiKind.Label || label.Text.Length == 0)
                continue;
            var size = label.FontSize > 0 ? label.FontSize : 12;
            var block = label.Text.Replace("\r", "").Split('\n').Length * ThemeDB.FallbackFont.GetHeight(size);
            var at = (label.Alignment / 3) switch
            {
                1 => label.Y + (label.Height - block) * 0.5,
                2 => label.Y + label.Height - block - 2,
                _ => label.Y + 2,
            };
            top = top is null ? at : Math.Min(top.Value, at);
        }
        return top;
    }

    private const double WindowInnerTop = 20; // the window style's top padding (GUISkin.window), below the title bar

    private (double X, double Y) _errorBefore;
    private double? _errorTextTopBefore;

    private static ExternalGuiElement? ViewOf(ExternalGuiWindow w) =>
        w.Elements.Where(e => e.Kind == ExternalGuiKind.ScrollView && e.Height > 100).OrderByDescending(e => e.Height).FirstOrDefault();

    private static Dictionary<string, object?> Describe(ExternalGuiWindow w) => new()
    {
        ["owner"] = w.Owner,
        ["id"] = w.Id,
        ["title"] = w.Title,
        ["x"] = Math.Round(w.X, 1),
        ["y"] = Math.Round(w.Y, 1),
        ["width"] = Math.Round(w.Width, 1),
        ["height"] = Math.Round(w.Height, 1),
        ["elements"] = w.Elements.Count,
    };

    private static Dictionary<string, object?> Scroll(ExternalGuiElement e) => new()
    {
        ["scrollY"] = Math.Round(e.ScrollY, 1),
        ["contentHeight"] = Math.Round(e.ContentHeight, 1),
        ["y"] = Math.Round(e.Y, 1),
        ["height"] = Math.Round(e.Height, 1),
        ["key"] = e.Key,
    };

    private void ShowErrorBox(NativeModuleProvider provider)
    {
        try
        {
            var type = (provider.Loader?.Assemblies ?? new List<Assembly>()).Select(a => a.GetType(ErrorClass)).FirstOrDefault(t => t is not null);
            if (type is null)
            {
                Fail("the KSPe error box class is not in the loaded mods");
                return;
            }
            var overloads = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).Where(m => m.Name == "Show").ToList();
            _report["showOverloads"] = overloads.Select(m => string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name))).ToArray();
            var method = overloads.FirstOrDefault(m => m.GetParameters() is { Length: 3 } ps && ps[0].ParameterType == typeof(string));
            if (method is null)
            {
                Fail("no Show(string, string, Action) overload");
                return;
            }
            // Plan 2034: the mod's own callers always pass an action (its Show overloads supply a lambda when they are given none): with null, the box
            // draws OK alone and skips Cancel (the message names Cancel). The action is a no-op here, so the harness does not quit KSP on OK.
            method.Invoke(null, new object?[] { LongMessage, ErrorAction, new Action(() => { }) });
            _report["errorShown"] = true;
        }
        catch (Exception e)
        {
            Fail("the error box failed: " + (e.InnerException ?? e).Message);
        }
    }

    private void MeasureLabels(ExternalGuiWindow box)
    {
        var measure = NativeModuleProvider.TextMeasure;
        var labels = box.Elements.Where(e => e.Kind == ExternalGuiKind.Label && e.Text.Length > 0).ToList();
        var rows = new List<string>();
        var overflowing = 0;
        foreach (var label in labels)
        {
            var size = label.FontSize > 0 ? label.FontSize : 12;
            var widest = 0.0;
            foreach (var line in label.Text.Replace("\r", "").Split('\n'))
                widest = Math.Max(widest, measure?.Invoke(line, size) ?? line.Length * size * 0.6);
            var fits = widest <= label.Width - 4 + 0.5;
            if (!fits)
                overflowing++;
            rows.Add($"{(fits ? "fits" : "OVERFLOWS")} width {label.Width:F0} needs {widest:F0} lines {label.Text.Split('\n').Length}: {label.Text.Replace("\n", "|")[..Math.Min(60, label.Text.Replace("\n", "|").Length)]}");
        }
        _report["labels"] = rows.ToArray();
        _report["labelsOverflowing"] = overflowing;
        Check(labels.Count > 0, "the error box has labels");
        Check(overflowing == 0, $"every label of the error box fits its rectangle: {overflowing} overflow");
    }

    /// <summary>Plan 2022: the harness window, drawn in every GUI pass while it is on (a mod's window is drawn the same way).</summary>
    private void ShowTestWindow(double width, double height)
    {
        _testRect = (0, 0, width, height);
        _testFirst = null;
        _testOn = true;
        if (!_stepAdded)
        {
            _stepAdded = true;
            NativeModuleProvider.AddGuiPassStep(DrawTestWindowStep);
        }
    }

    private void DrawTestWindowStep()
    {
        if (!_testOn)
            return;
        // The answer is kept as a mod keeps it: the next pass passes the rectangle it was answered with back in.
        _testRect = NativeModuleProvider.DrawTestWindow(TestOwner, TestId, _testRect.X, _testRect.Y, _testRect.Width, _testRect.Height, TestTitle, true,
            "Harness window: a mod's own rectangle at 0,0");
    }

    private static ExternalGuiWindow? FindTest(ExternalGuiLayer layer) =>
        layer.Windows.FirstOrDefault(x => !x.Screen && x.Owner == TestOwner && x.Id == TestId);

    /// <summary>Plan 2022: the harness window's centre against the drawing area's centre (a few px), and its first shown position.</summary>
    private void CheckCentred(ExternalGuiWindow w, string size, string tag)
    {
        var screen = GetViewport().GetVisibleRect().Size;
        var cx = w.X + w.Width / 2;
        var cy = w.Y + w.Height / 2;
        var dx = cx - screen.X / 2;
        var dy = cy - screen.Y / 2;
        var first = _testFirst ?? (w.X, w.Y);
        _centred.Add(new Dictionary<string, object?>
        {
            ["size"] = size,
            ["screen"] = $"{screen.X:F0}x{screen.Y:F0}",
            ["firstShownX"] = Math.Round(first.X, 1),
            ["firstShownY"] = Math.Round(first.Y, 1),
            ["x"] = Math.Round(w.X, 1),
            ["y"] = Math.Round(w.Y, 1),
            ["width"] = Math.Round(w.Width, 1),
            ["height"] = Math.Round(w.Height, 1),
            ["centreOffsetX"] = Math.Round(dx, 1),
            ["centreOffsetY"] = Math.Round(dy, 1),
        });
        Check(Math.Abs(dx) <= 4 && Math.Abs(dy) <= 4,
            $"a window that opens at the top left ({size}) opens centred: centre {cx:F0},{cy:F0} against the screen centre {screen.X / 2:F0},{screen.Y / 2:F0}");
        _flow.SaveShot(Path.Combine(_outDir, $"modwindow-{_tag}-{tag}.png"));
    }

    private void Check(bool ok, string what)
    {
        if (!ok)
            _failures.Add(what);
        GD.Print((ok ? "[modwindow] ok: " : "[modwindow] FAILED: ") + what);
    }

    private void Fail(string what)
    {
        _failures.Add(what);
        GD.Print("[modwindow] FAILED: " + what);
    }

    private void Finish()
    {
        if (_done)
            return;
        _done = true;
        // Plan 2036: no mod window is first shown over a head panel, and no window title is an object's name.
        _report["firstShownOverHud"] = _firstOverlaps.ToArray();
        _report["rawTitles"] = _rawTitles.ToArray();
        Check(_firstOverlaps.Count == 0, $"no mod window is first shown over a head panel ({_firstOverlaps.Count}): " + string.Join("; ", _firstOverlaps.Take(4)));
        Check(_rawTitles.Count == 0, $"no window title is a raw object name ({_rawTitles.Count}): " + string.Join("; ", _rawTitles.Take(4)));
        _report["failures"] = _failures.ToArray();
        _report["centred"] = _centred;
        _report["firstShown"] = _firstShown.Values.ToArray();
        File.WriteAllText(Path.Combine(_outDir, $"harness-modwindow-{_tag}.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
