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
using Periapsis.Data.Scene;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Diagnostics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>version</c> scenario (plan 641): the version label and the pause menu's Report bug. The start menu, the space centre, the SPH and the VAB, the flight, the map, the pause menu and the
/// tracking station are visited; in each the label must exist, be visible, read the build's version (no game name), lie inside the window and cover no label, button or readout of the scene. The label's
/// layer must be above the loading screen's. In the pause menu the Report bug button is pressed (a scripted run opens nothing: the folder and the address are only recorded): the folder must hold a
/// screenshot and the log, the address must be a GitHub new-issue address under the length cap with the version, the headings and a log tail, and must hold no user name and no home folder.
/// Writes <c>harness-version.json</c> (with <c>"version"</c>) and <c>version-*.png</c>. Arguments as <c>pause</c>: <c>-install</c>, <c>-saves</c> and <c>-content-settings</c> are required, <c>-out</c>.
/// </summary>
public sealed partial class VersionCheck : Node, IBootFlowCheck
{
    public const string Scenario = "version";

    private const string GameName = "Version harness game";
    private const double Timeout = 600.0;

    private readonly List<Func<bool>> _steps = new();
    private readonly Dictionary<string, object?> _report = new();
    private readonly Dictionary<string, object?> _labels = new();
    private readonly List<string> _failures = new();
    private BootFlow _flow = null!;
    private string _outDir = "";
    private StartMenu? _menu;
    private int _index;
    private int _frames;
    private double _stepSeconds;
    private double _seconds;
    private bool _done;
    private bool _stepStarted;

    private Boot Flight => _flow.Flight!;

    public static VersionCheck? Create(BootFlow flow, string[] args)
    {
        var install = FlowCheckInput.Arg(args, "-install");
        var settings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        if (string.IsNullOrWhiteSpace(install) || string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves))
        {
            GD.PushError("-harness version needs -install <dir>, -saves <dir> and -content-settings <file>: it never runs against the player's own settings or games.");
            return null;
        }
        if (!InstallValidator.Validate(install).IsValid)
        {
            GD.PushError($"-install '{install}' is not a valid install folder.");
            return null;
        }
        var check = new VersionCheck { _flow = flow, _outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir() };
        Directory.CreateDirectory(check._outDir);
        Directory.CreateDirectory(saves);
        ContentRootSettingsStore.Save(ContentRootSettings.WithInstall(install), settings);
        check._report["savesRoot"] = Path.GetFullPath(saves);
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
            GD.PushError($"[Periapsis.Godot] version scenario step {_index} failed: {ex}");
            Fail($"step {_index} threw {ex.GetType().Name}: {ex.Message}");
        }
    }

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

    private static void Press(BaseButton? button) => button?.EmitSignal(BaseButton.SignalName.Pressed);

    private static void PressKey(Key key)
    {
        FlowCheckInput.Key(key, true);
        FlowCheckInput.Key(key, false);
    }

    private string InstallCraft(string folder, string name) => Path.Combine(_flow.InstallRoot, "Ships", folder, name + ".craft");

    private void BuildSteps()
    {
        // The start menu, then a new game and the hub.
        _steps.Add(() =>
        {
            if (_menu is null || _frames < 6)
                return false;
            CheckLabel("start menu");
            Shot("version-menu.png");
            Check(VersionLabel.LayerIndex > LoadingScreen.LayerIndex, "the version label's layer must be above the loading screen's");
            _report["labelLayer"] = VersionLabel.LayerIndex;
            _report["loadingLayer"] = LoadingScreen.LayerIndex;
            _menu.CreateGame(GameName);
            return true;
        });
        WaitUntil(() => _flow.Flight is { HubActive: true, Site.Done: true, TerrainSettled: true }, 420, "the hub");
        WaitSeconds(1.0);
        Do(() => CheckLabel("space centre"));
        Do(() => Shot("version-hub.png"));

        // The SPH, then the VAB.
        DoThenWait(() => Check(Flight.OpenEditor(CraftFacility.Sph) is not null, "the SPH must open"), 2);
        WaitUntil(() => Flight.ActiveEditor?.InteriorReady == true, 120, "the SPH interior");
        WaitSeconds(1.0);
        Do(() => CheckLabel("SPH editor"));
        Do(() => Shot("version-sph.png"));
        DoThenWait(() => Flight.CloseEditor(), 3);
        DoThenWait(() => Check(Flight.OpenEditor(CraftFacility.Vab) is { } editor && editor.LoadFile(InstallCraft("VAB", "Kerbal X")), "the VAB must open and load the Kerbal X"), 2);
        WaitUntil(() => Flight.ActiveEditor?.InteriorReady == true, 120, "the VAB interior");
        WaitSeconds(1.0);
        Do(() => CheckLabel("VAB editor"));
        Do(() => Shot("version-vab.png"));

        // The flight and the map.
        DoThenWait(() => Flight.ActiveEditor!.Launch(), 2);
        WaitUntil(() => Flight is { HubActive: false, Session.VesselCount: 1 }, 60, "the launch");
        WaitSeconds(4.0);
        Do(() => CheckLabel("flight"));
        Do(() => Shot("version-flight.png"));
        DoThenWait(() => PressKey(Key.M), 6);
        Do(() => CheckLabel("map"));
        Do(() => Shot("version-map.png"));
        DoThenWait(() => PressKey(Key.M), 6);

        // The pause menu and Report bug.
        DoThenWait(() => PressKey(Key.Escape), 4);
        Do(() => Check(Flight.OpenPauseMenuWindow?.ReportBugButton is not null, "the pause menu must have a Report bug button"));
        Do(() => CheckLabel("pause menu"));
        Do(() => ExternalOpen.Opened.Clear());
        DoThenWait(() => Press(Flight.OpenPauseMenuWindow?.ReportBugButton), 4);
        Do(CheckReport);
        Do(() => Shot("version-pause.png"));
        DoThenWait(() => Press(Flight.OpenPauseMenuWindow?.SpaceCentreButton), 3);
        WaitUntil(() => Flight is { HubActive: true, Site.Done: true, TerrainSettled: true }, 120, "the hub again");

        // The tracking station.
        DoThenWait(() => Flight.EnterTrackingStation(), 4);
        WaitUntil(() => Flight is { TrackingActive: true, Tracking.View.Visible: true }, 30, "the tracking station");
        WaitSeconds(1.0);
        Do(() => CheckLabel("tracking station"));
        Do(() => Shot("version-tracking.png"));
    }

    /// <summary>The label is there, reads the build's version, lies in the window and covers no label, button or readout.</summary>
    private void CheckLabel(string scene)
    {
        var version = _flow.Version;
        if (version is null || !GodotObject.IsInstanceValid(version) || !version.IsInsideTree())
        {
            Check(false, $"{scene}: there is no version label");
            return;
        }
        var label = version.Label;
        var rect = label.GetGlobalRect();
        var window = new Rect2(Vector2.Zero, _flow.GetViewport().GetVisibleRect().Size);
        var covered = new List<string>();
        Collect(_flow, rect, covered);
        var present = version.Visible && label.IsVisibleInTree() && label.Text == BuildInfo.DisplayWithChannel;
        Check(present, $"{scene}: the version label must be visible and read '{BuildInfo.DisplayWithChannel}', reads '{label.Text}'");
        Check(window.Encloses(rect), $"{scene}: the version label {rect} must lie inside the window {window}");
        Check(covered.Count == 0, $"{scene}: the version label covers {string.Join(", ", covered)}");
        // Plan 960: the flight's SAS window (a panel, not one of the buttons above) must clear the label by a gap, not just touch it.
        if (FindReadouts(_flow) is { } readouts && readouts.IsVisibleInTree())
        {
            var hold = readouts.HoldPanel.GetGlobalRect();
            Check(!hold.Intersects(rect) && hold.End.Y <= rect.Position.Y - 1f, $"{scene}: the SAS window {hold} must end above the version label {rect}");
        }
        Check(!label.Text.Contains("Kerbal", StringComparison.OrdinalIgnoreCase), $"{scene}: the version text names the game");
        _labels[scene] = new Dictionary<string, object?>
        {
            ["text"] = label.Text, ["visible"] = present, ["x"] = Math.Round(rect.Position.X, 1), ["y"] = Math.Round(rect.Position.Y, 1), ["w"] = Math.Round(rect.Size.X, 1), ["h"] = Math.Round(rect.Size.Y, 1),
            ["coveredElements"] = covered.ToArray(),
        };
    }

    private static FlightReadouts? FindReadouts(Node node)
    {
        if (node is FlightReadouts found)
            return found;
        foreach (var child in node.GetChildren())
            if (FindReadouts(child) is { } inChild)
                return inChild;
        return null;
    }

    /// <summary>Names the visible text, buttons and bars under <paramref name="node"/> (the version label and the frame counter left out) whose rectangle meets <paramref name="rect"/>.</summary>
    private static void Collect(Node node, Rect2 rect, List<string> covered)
    {
        if (node is VersionLabel or FpsCounter)
            return;
        if (node is Control control && control.IsVisibleInTree() && (control is BaseButton || control is Godot.Range || control is Label { Text.Length: > 0 }) && ClippedRect(control).Intersects(rect))
            covered.Add(control.GetPath().ToString().Split('/').TakeLast(3).Aggregate((a, b) => a + "/" + b));
        foreach (var child in node.GetChildren())
            Collect(child, rect, covered);
    }

    /// <summary>The part of the control's rectangle that is drawn: cut by every ancestor that clips its contents (a scroll area hides what scrolled out of it).</summary>
    private static Rect2 ClippedRect(Control control)
    {
        var rect = control.GetGlobalRect();
        for (var parent = control.GetParent(); parent is not null; parent = parent.GetParent())
        {
            if (parent is Control { ClipContents: true } clip)
                rect = rect.Intersection(clip.GetGlobalRect());
        }
        return rect;
    }

    private void CheckReport()
    {
        var result = Flight.LastBugReport;
        Check(result is not null, "Report bug must make a report");
        if (result is null)
            return;
        var userName = System.Environment.UserName;
        var home = System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile);
        var url = result.Url ?? "";
        var decoded = Uri.UnescapeDataString(url);
        _report["reportFolder"] = BugReport.ScrubPaths(result.Folder, BugReporter.PersonalStrings());
        _report["reportUrlLength"] = url.Length;
        _report["reportUrlStart"] = decoded[..Math.Min(420, decoded.Length)];
        _report["reportUrlLogLines"] = decoded.Count(c => c == '\n');
        _report["reportOpenedCount"] = ExternalOpen.Opened.Count;
        Check(Directory.Exists(result.Folder), "the report folder must exist");
        Check(result.Screenshot is not null && File.Exists(result.Screenshot) && new FileInfo(result.Screenshot).Length > 1000, "the report folder must hold a screenshot");
        Check(File.Exists(result.LogFile) && File.ReadAllText(result.LogFile).Contains("version " + BuildInfo.Display, StringComparison.Ordinal), "the saved log must hold the version line the run began with");
        Check(Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(result.LogFile))) is not null && Path.GetFileName(Path.GetDirectoryName(result.Folder)) == "BugReports", "the report must be in a BugReports folder");
        Check(Path.GetDirectoryName(Path.GetDirectoryName(result.Folder)) == Path.GetDirectoryName(_flow.SavesRoot.TrimEnd('/', '\\')), "the BugReports folder must lie beside the saves root");
        Check(url.StartsWith("https://github.com/", StringComparison.Ordinal) && url.Contains("/issues/new?title=", StringComparison.Ordinal), $"the address must be a GitHub new-issue address: {url[..Math.Min(80, url.Length)]}");
        Check(url.Length <= BugReport.MaxUrlLength, $"the address must be at most {BugReport.MaxUrlLength} characters, is {url.Length}");
        Check(decoded.Contains("**Version:** " + BuildInfo.Display, StringComparison.Ordinal) && decoded.Contains("**Scene:** flight", StringComparison.Ordinal), "the body must carry the version and the scene");
        Check(decoded.Contains("### What happened", StringComparison.Ordinal) && decoded.Contains("### Steps to reproduce", StringComparison.Ordinal), "the body must carry the headings");
        Check(decoded.Contains("### Log tail", StringComparison.Ordinal), "the body must carry a log tail");
        Check(userName.Length < 3 || !decoded.Contains(userName, StringComparison.OrdinalIgnoreCase), "the address must hold no user name");
        Check(home.Length < 3 || (!decoded.Contains(home, StringComparison.OrdinalIgnoreCase) && !decoded.Contains(home.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase)), "the address must hold no home folder");
        Check(ExternalOpen.Opened.Count == 2 && ExternalOpen.Opened[0] == result.Folder && ExternalOpen.Opened[1] == url, $"the folder and then the address must be opened ({ExternalOpen.Opened.Count} targets)");
        Check(Flight.Paused, "Report bug must leave the pause menu up");
    }

    private void Fail(string what)
    {
        _failures.Add(what);
        Finish();
    }

    private void Finish()
    {
        if (_done)
            return;
        _done = true;
        _report["labels"] = _labels;
        _report["totalSeconds"] = Math.Round(_seconds, 1);
        _report["failures"] = _failures.ToArray();
        _report["passed"] = _failures.Count == 0;
        File.WriteAllText(Path.Combine(_outDir, "harness-version.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] version scenario {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
