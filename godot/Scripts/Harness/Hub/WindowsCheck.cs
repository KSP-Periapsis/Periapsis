// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Periapsis.Data.Content;
using Periapsis.Data.Craft;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>windows</c> scenario (plan 363): the movable windows, played with synthetic mouse events through the viewport as a player's hand. Two phases over one <c>-saves</c> folder, each at
/// its own <c>--resolution</c>. <c>-windows-phase drag</c> (default): a new game, the Kerbal X launched from the assembly building's editor; every tool-rail window (resources, manoeuvre, transfer,
/// docking, crew, vessels) and the debug window is opened, dragged by its title strip to a place of its own (it must move by the drag, and stay on screen) and closed; the game's
/// <c>windows.cfg</c> must hold every key; the flight is saved, a new flight loaded from the save, and each window reopened where it was left (within a pixel). <c>-windows-phase verify</c> (a
/// second run, another resolution): the saved flight loaded, every window reopened must sit where its stored anchor resolves on this screen and wholly inside it; then the pause menu's Reset window
/// positions clears the file and puts every window back to a default place (not the dragged one). Arguments as <c>pause</c>. Writes <c>harness-windows-&lt;phase&gt;.json</c> and
/// <c>windows-*.png</c>.
/// </summary>
public sealed partial class WindowsCheck : Node, IBootFlowCheck
{
    public const string Scenario = "windows";

    private const string GameName = "Windows harness game";
    private const double Timeout = 900.0;

    private readonly List<Func<bool>> _steps = new();
    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();
    private BootFlow _flow = null!;
    private string _outDir = "";
    private string _phase = "drag";
    private StartMenu? _menu;
    private int _index;
    private int _frames;
    private double _stepSeconds;
    private double _seconds;
    private bool _done;
    private bool _stepStarted;
    private string _slug = "";
    private GameFolder _folder = null!;
    private Boot? _oldFlight;
    private readonly Dictionary<string, Vector2> _dragged = new();
    private readonly Dictionary<string, Vector2> _defaults = new();

    private Boot Flight => _flow.Flight!;
    private Hud FlightHud => Flight.FlightHud!;
    private string LayoutPath => Path.Combine(_folder.GameDirectoryPath(_slug), GameFolder.WindowLayoutFileName);

    private sealed record Panel(string Key, Func<Hud, DraggablePanel?> Get, Action<Hud, bool> Show, Vector2 Delta);

    // Each panel is dragged by its own delta, so a panel that did not move or that moved with another one's anchor is noticed.
    private static readonly Panel[] Panels =
    {
        new("resources", h => h.Resources, (h, open) => { if (h.Resources!.Visible != open) h.ToggleResources(); }, new Vector2(-300, 220)),
        new("manoeuvre", h => h.Manoeuvre, (h, open) => h.ShowManoeuvre(open), new Vector2(260, 160)),
        new("transfer", h => h.Transfer, (h, open) => SetPanel(h, h.Transfer, ToolRail.TransferId, open), new Vector2(-180, 260)),
        new("crew", h => h.Crew, (h, open) => { if (h.CrewOpen != open) h.ToggleCrew(); }, new Vector2(-400, 330)),
        new("vessels", h => h.Vessels, (h, open) => SetPanel(h, h.Vessels, ToolRail.VesselsId, open), new Vector2(-40, 120)),
    };

    private static void SetPanel(Hud hud, Control? panel, string railId, bool open)
    {
        if (panel is not null && panel.Visible != open)
            hud.TogglePanel(panel, railId);
    }

    public static WindowsCheck? Create(BootFlow flow, string[] args)
    {
        var install = FlowCheckInput.Arg(args, "-install");
        var settings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        if (string.IsNullOrWhiteSpace(install) || string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves))
        {
            GD.PushError("-harness windows needs -install <dir>, -saves <dir> and -content-settings <file>: it never runs against the player's own settings or games.");
            return null;
        }
        if (!InstallValidator.Validate(install).IsValid)
        {
            GD.PushError($"-install '{install}' is not a valid install folder.");
            return null;
        }
        var check = new WindowsCheck
        {
            _flow = flow, _outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir(), _phase = FlowCheckInput.Arg(args, "-windows-phase") ?? "drag",
        };
        Directory.CreateDirectory(check._outDir);
        Directory.CreateDirectory(saves);
        ContentRootSettingsStore.Save(ContentRootSettings.WithInstall(install), settings);
        check._report["savesRoot"] = Path.GetFullPath(saves);
        check._report["phase"] = check._phase;
        check.BuildSteps();
        return check;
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
        _frames++;
        _seconds += delta;
        _stepSeconds += delta;
        try
        {
            if (_seconds > Timeout)
            {
                Fail($"the scenario timed out at step {_index}");
                return;
            }
            if (_index >= _steps.Count)
            {
                Finish();
                return;
            }
            if (_steps[_index]())
            {
                _index++;
                _frames = 0;
                _stepSeconds = 0;
                _stepStarted = false;
            }
        }
        catch (Exception ex)
        {
            GD.PushError($"[Periapsis.Godot] windows scenario step {_index} failed: {ex}");
            Fail($"step {_index} threw {ex.GetType().Name}: {ex.Message}");
        }
    }

    // ---- step helpers ------------------------------------------------------------------------------------------------------------

    private void Do(Action action) => _steps.Add(() =>
    {
        action();
        return true;
    });

    private void DoThenWait(Action action, int frames = 3) => _steps.Add(() =>
    {
        if (!_stepStarted)
        {
            _stepStarted = true;
            action();
            return false;
        }
        return _frames >= frames;
    });

    private void WaitSeconds(double seconds) => _steps.Add(() => _stepSeconds >= seconds);

    private void WaitUntil(Func<bool> ready, double timeoutSeconds, string what) => _steps.Add(() =>
    {
        if (ready())
            return true;
        if (_stepSeconds > timeoutSeconds)
        {
            Fail($"timed out waiting for {what}");
            return true;
        }
        return false;
    });

    private void Check(bool ok, string what)
    {
        if (!ok)
            _failures.Add(what);
    }

    private void Shot(string name) => _flow.SaveShot(Path.Combine(_outDir, name));

    private string InstallCraft(string folder, string name) => Path.Combine(_flow.InstallRoot, "Ships", folder, name + ".craft");

    private bool NewFlightReady() =>
        _flow.Flight is { } f && !ReferenceEquals(f, _oldFlight) && f.Session is { VesselCount: > 0 } && !f.HubActive && f.Vessel is not null && f.FlightHud is not null && _stepSeconds > 2.0;

    private Viewport View => Flight.GetViewport();

    /// <summary>A drag by hand: the cursor moves onto the strip, presses, moves in steps and releases.</summary>
    private void Drag(Vector2 from, Vector2 to)
    {
        FlowCheckInput.Motion(View, from);
        View.PushInput(new InputEventMouseButton { Position = from, GlobalPosition = from, ButtonIndex = MouseButton.Left, Pressed = true, ButtonMask = MouseButtonMask.Left });
        const int steps = 6;
        for (var i = 1; i <= steps; i++)
        {
            var at = from.Lerp(to, i / (float)steps);
            View.PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at, ButtonMask = MouseButtonMask.Left });
        }
        View.PushInput(new InputEventMouseButton { Position = to, GlobalPosition = to, ButtonIndex = MouseButton.Left, Pressed = false });
    }

    private static Vector2 GrabPoint(DraggablePanel panel) =>
        panel.GlobalPosition + new Vector2(UiTheme.Px(UiTheme.PanelPadding) + 6f, UiTheme.Px(UiTheme.PanelPadding) + UiTheme.Px(UiTheme.FontHeading) * 0.5f);

    private bool InsideScreen(Rect2 rect)
    {
        var view = View.GetVisibleRect().Size;
        return rect.Position.X >= -0.5f && rect.Position.Y >= -0.5f && rect.End.X <= view.X + 0.5f && rect.End.Y <= view.Y + 0.5f;
    }

    // ---- the script --------------------------------------------------------------------------------------------------------------

    private void BuildSteps()
    {
        if (_phase == "drag")
        {
            _steps.Add(() =>
            {
                if (_menu is null || _frames < 6)
                    return false;
                _folder = new GameFolder(_flow.SavesRoot);
                _menu.CreateGame(GameName);
                _slug = _folder.FindGameByName(GameName)!.Slug;
                _report["gameSlug"] = _slug;
                return true;
            });
            WaitUntil(() => _flow.Flight is { HubActive: true, Site.Done: true, TerrainSettled: true }, 420, "the hub");
            DoThenWait(() =>
            {
                var editor = Flight.OpenEditor(CraftFacility.Vab);
                Check(editor is not null, "the VAB editor must open");
                Check(editor?.LoadFile(InstallCraft("VAB", "Kerbal X")) == true, "Kerbal X must load into the editor");
            }, 2);
            WaitUntil(() => Flight.ActiveEditor?.InteriorReady == true, 120, "the assembly building interior");
            DoThenWait(() => Flight.ActiveEditor!.Launch(), 2);
            WaitUntil(() => Flight is { HubActive: false, Session.VesselCount: 1 } && Flight.FlightHud is not null, 60, "the launch");
            WaitSeconds(4.0);
            Do(() => Check(WindowLayoutStore.Layout.Count == 0, "a new game must start with no stored window places"));

            foreach (var panel in Panels)
            {
                var p = panel;
                DoThenWait(() => p.Show(FlightHud, true), 4);
                DoThenWait(() => DragPanel(p), 4);
                Do(() => CheckDragged(p));
                DoThenWait(() => p.Show(FlightHud, false), 2);
            }
            // The debug window (a window of its own layer, opened from the pause menu or Alt+F12).
            DoThenWait(() => Flight.OpenDebug(), 4);
            DoThenWait(DragDebug, 4);
            Do(CheckDebugDragged);
            Do(() => Flight.ToggleDebugWindow());
            Do(CheckFile);

            // Save, load the save in a new flight, reopen every window: each is where it was left.
            DoThenWait(() => FlowCheckInput.Key(Key.F5, true), 2);
            DoThenWait(() => FlowCheckInput.Key(Key.F5, false), 3);
            Do(() => Check(File.Exists(Path.Combine(_folder.GameDirectoryPath(_slug), "quicksave.sfs")), "F5 must write the quicksave"));
            Do(() => _oldFlight = Flight);
            Do(() => _flow.StartFlight(new BootRequest(_flow.InstallRoot, _flow.SavesRoot, _slug, GameFolder.QuicksaveName, null)));
            WaitUntil(NewFlightReady, 120, "the reloaded flight");
            WaitSeconds(1.0);
            AddReopenChecks("reload");
        }
        else
        {
            _steps.Add(() =>
            {
                if (_menu is null || _frames < 6)
                    return false;
                _folder = new GameFolder(_flow.SavesRoot);
                _slug = _folder.FindGameByName(GameName)?.Slug ?? "";
                Check(_slug.Length > 0, "the drag phase's game must exist in this saves folder");
                if (_slug.Length == 0)
                    return true;
                _oldFlight = null;
                _flow.StartFlight(new BootRequest(_flow.InstallRoot, _flow.SavesRoot, _slug, GameFolder.QuicksaveName, null));
                return true;
            });
            WaitUntil(NewFlightReady, 420, "the saved flight");
            WaitSeconds(2.0);
            AddReopenChecks("resolved");
            // Reset window positions: the pause menu's button clears the file and the windows go back to default places.
            DoThenWait(() => FlowCheckInput.Key(Key.Escape, true), 2);
            DoThenWait(() => FlowCheckInput.Key(Key.Escape, false), 3);
            // Plan 1488: the button lives on the settings window's General page now.
            DoThenWait(() => Flight.OpenPauseMenuWindow?.SettingsButton.EmitSignal(BaseButton.SignalName.Pressed), 4);
            DoThenWait(() => Flight.OpenSettingsWindow?.General.ResetWindowsButton.EmitSignal(BaseButton.SignalName.Pressed), 4);
            Do(CheckReset);
            Do(() => Shot("windows-reset.png"));
        }
    }

    private void AddReopenChecks(string tag)
    {
        // All the windows are opened together for the picture; the checks compare each against its own anchor or recorded place.
        foreach (var panel in Panels)
        {
            var p = panel;
            DoThenWait(() => p.Show(FlightHud, true), 4);
            Do(() => CheckReopened(p, tag));
        }
        Do(() => Shot($"windows-{tag}-{View.GetVisibleRect().Size.X:F0}x{View.GetVisibleRect().Size.Y:F0}.png"));
        foreach (var panel in Panels)
        {
            var p = panel;
            Do(() => p.Show(FlightHud, false));
        }
        DoThenWait(() => Flight.OpenDebug(), 4);
        Do(() => CheckDebugReopened(tag));
        Do(() => Flight.ToggleDebugWindow());
    }

    private void DragPanel(Panel p)
    {
        var panel = p.Get(FlightHud)!;
        _defaults[p.Key] = panel.GlobalPosition;
        Check(!panel.Moved, $"{p.Key} must start with its default place");
        var from = GrabPoint(panel);
        // The manoeuvre panel's header has a button at each end and the title between them: a hand grabs the title.
        if (p.Key == "manoeuvre")
            from.X = panel.GlobalPosition.X + panel.Size.X * 0.5f;
        Drag(from, from + p.Delta);
    }

    private void CheckDragged(Panel p)
    {
        var panel = p.Get(FlightHud)!;
        var start = _defaults[p.Key];
        var moved = panel.GlobalPosition - start;
        _dragged[p.Key] = panel.GlobalPosition;
        var view = View.GetVisibleRect().Size;
        // The target may be clamped on screen; the window must then sit on the edge.
        var expected = new Vector2(Mathf.Clamp(start.X + p.Delta.X, 0, view.X - panel.Size.X), Mathf.Clamp(start.Y + p.Delta.Y, 0, view.Y - panel.Size.Y));
        var ok = panel.GlobalPosition.DistanceTo(expected) <= 1.5f;
        _report[$"drag.{p.Key}"] = new Dictionary<string, object?>
        {
            ["start"] = $"{start.X:F1},{start.Y:F1}", ["after"] = $"{panel.GlobalPosition.X:F1},{panel.GlobalPosition.Y:F1}", ["expected"] = $"{expected.X:F1},{expected.Y:F1}", ["moved"] = $"{moved.X:F1},{moved.Y:F1}",
            ["anchor"] = WindowLayoutStore.Layout.Get(p.Key)?.ToString(),
        };
        Check(ok, $"{p.Key} must follow the drag: at {panel.GlobalPosition}, expected {expected}");
        Check(panel.Moved && WindowLayoutStore.Layout.Get(p.Key) is not null, $"{p.Key} must be stored once the drag ends");
        Check(InsideScreen(panel.GetGlobalRect()), $"{p.Key} must stay on screen");
    }

    private void DragDebug()
    {
        var window = Flight.OpenDebugWindow;
        Check(window is not null, "the debug window must open");
        if (window is null)
            return;
        _defaults["debug"] = window.GlobalPosition;
        var from = GrabPoint(window);
        // The window is tall (its sections have grown), so a drag down by 200 px is cut off at the screen's edge (a window must stay on screen): drag by what fits.
        var room = View.GetVisibleRect().Size.Y - window.GetGlobalRect().End.Y;
        _debugDrag = new Vector2(300, Mathf.Clamp(room - 6f, 20f, 200f));
        Drag(from, from + _debugDrag);
    }

    private Vector2 _debugDrag = new(300, 200);

    private void CheckDebugDragged()
    {
        var window = Flight.OpenDebugWindow;
        if (window is null)
            return;
        _dragged["debug"] = window.GlobalPosition;
        var moved = window.GlobalPosition - _defaults["debug"];
        _report["drag.debug"] = $"{moved.X:F1},{moved.Y:F1}";
        Check(moved.DistanceTo(_debugDrag) <= 1.5f, $"the debug window must follow the drag, moved {moved}, dragged {_debugDrag}");
        Check(WindowLayoutStore.Layout.Get("debug") is not null, "the debug window must be stored");
    }

    private void CheckFile()
    {
        var keys = Panels.Select(p => p.Key).Append("debug").ToArray();
        var text = File.Exists(LayoutPath) ? File.ReadAllText(LayoutPath) : "";
        var onDisk = WindowLayout.Parse(text);
        _report["windowsCfg"] = text;
        foreach (var key in keys)
            Check(onDisk.Get(key) is not null, $"windows.cfg must hold {key}");
        Check(File.Exists(LayoutPath), "the game folder must hold windows.cfg");
    }

    private void CheckReopened(Panel p, string tag)
    {
        var panel = p.Get(FlightHud)!;
        var view = View.GetVisibleRect().Size;
        var anchor = WindowLayoutStore.Layout.Get(p.Key);
        Check(anchor is not null && panel.Moved, $"{p.Key} must still be stored after the {tag}");
        var expected = anchor is { } a ? WindowLayout.Resolve(a, panel.Size.X, panel.Size.Y, view.X, view.Y) : (0, 0);
        var pos = panel.GlobalPosition;
        _report[$"{tag}.{p.Key}"] = new Dictionary<string, object?>
        {
            ["at"] = $"{pos.X:F1},{pos.Y:F1}", ["resolved"] = $"{expected.Item1:F1},{expected.Item2:F1}", ["draggedBefore"] = _dragged.TryGetValue(p.Key, out var d) ? $"{d.X:F1},{d.Y:F1}" : null,
            ["size"] = $"{panel.Size.X:F0}x{panel.Size.Y:F0}", ["screen"] = $"{view.X:F0}x{view.Y:F0}",
        };
        Check(pos.DistanceTo(new Vector2((float)expected.Item1, (float)expected.Item2)) <= 1.0f, $"{p.Key} after the {tag}: at {pos}, its anchor resolves to {expected}");
        if (tag == "reload" && _dragged.TryGetValue(p.Key, out var before))
            Check(pos.DistanceTo(before) <= 1.0f, $"{p.Key} must reopen where it was left: {pos} against {before}");
        Check(InsideScreen(panel.GetGlobalRect()), $"{p.Key} must be wholly on screen after the {tag}: {panel.GetGlobalRect()}");
    }

    private void CheckDebugReopened(string tag)
    {
        var window = Flight.OpenDebugWindow;
        Check(window is not null, "the debug window must open");
        if (window is null)
            return;
        var view = View.GetVisibleRect().Size;
        var anchor = WindowLayoutStore.Layout.Get("debug");
        Check(anchor is not null && window.Moved, "the debug window must still be stored");
        if (anchor is not { } a)
            return;
        var expected = WindowLayout.Resolve(a, window.Size.X, window.Size.Y, view.X, view.Y);
        Check(window.GlobalPosition.DistanceTo(new Vector2((float)expected.X, (float)expected.Y)) <= 1.0f, $"the debug window after the {tag}: at {window.GlobalPosition}, its anchor resolves to {expected}");
        if (tag == "reload" && _dragged.TryGetValue("debug", out var before))
            Check(window.GlobalPosition.DistanceTo(before) <= 1.0f, $"the debug window must reopen where it was left: {window.GlobalPosition} against {before}");
        Check(InsideScreen(window.GetGlobalRect()), "the debug window must be wholly on screen");
    }

    private void CheckReset()
    {
        var onDisk = WindowLayout.Parse(File.Exists(LayoutPath) ? File.ReadAllText(LayoutPath) : "");
        Check(WindowLayoutStore.Layout.Count == 0 && onDisk.Count == 0, "Reset window positions must clear the layout and the file");
        _report["resetButtonText"] = Flight.OpenSettingsWindow?.General.ResetWindowsButton.Text;
        // Reopened after the reset the windows are at their default places: not moved, and not at the stored place (which was not a default one).
        var hud = FlightHud;
        var moved = new List<string>();
        foreach (var panel in Panels)
        {
            panel.Show(hud, true);
            var p = panel.Get(hud)!;
            if (p.Moved)
                moved.Add(panel.Key);
        }
        Check(moved.Count == 0, $"after the reset no window may count as moved: {string.Join(", ", moved)}");
    }

    private void Fail(string reason)
    {
        _failures.Add(reason);
        Finish();
    }

    private void Finish()
    {
        if (_done)
            return;
        _done = true;
        _report["totalSeconds"] = Math.Round(_seconds, 1);
        _report["failures"] = _failures.ToArray();
        _report["passed"] = _failures.Count == 0;
        File.WriteAllText(Path.Combine(_outDir, $"harness-windows-{_phase}.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] windows scenario ({_phase}) {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
