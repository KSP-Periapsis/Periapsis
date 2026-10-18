// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Godot;
using Periapsis.Data.Content;
using Periapsis.Data.Scene;
using Periapsis.Data.Settings;
using Periapsis.Sim.Save;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>deploy-debug</c> scenario (plan 332): the six requests of the plan, played through the screens a player uses. A new game is made in the start menu; the Kerbal X is loaded into
/// the assembly building's editor. (1) A panel's deploy toggle plays its animation in the editor (the fraction passes through the middle and ends at the new state, the drawn part grows
/// and shrinks), the whole symmetry set follows, and the chosen "extended" state is what the launched craft starts in, posed extended. (2) A left press outside an open part window closes it,
/// a pinned window stays, a press inside stays, a right click on empty space closes it too. (3) In flight the extended panels carry covering colliders (more spheres, reaching past the pod),
/// the craft stands still on the pad with them, and in the ascent the air tears them off with a flight message once the dynamic pressure passes their tolerance. (4) The tracking rate is read
/// from the sim's facing vector in orbit against the constant. (5) The frame-rate counter is off by default, shows in the menu, hub, editor and flight in each corner, and the settings window's
/// buttons switch it. (6) Alt+F12 opens the debug window, whose Set orbit and Land buttons put the active craft into a circular orbit and at rest on the surface of two bodies.
/// Arguments as <c>hub</c>: <c>-install</c>, <c>-saves</c>, <c>-content-settings</c> (required, never the player's own), <c>-game-settings</c>, <c>-out</c>. Writes <c>harness-deploy-debug.json</c> and
/// <c>deploy-debug-*.png</c>. Exit 1 on a failed check.
/// </summary>
public sealed partial class DeployDebugCheck : Node, IBootFlowCheck
{
    public const string Scenario = "deploy-debug";

    private const string GameName = "Deploy debug harness game";
    private const double Timeout = 1500.0;

    private readonly List<Func<bool>> _steps = new();
    private readonly Dictionary<string, object?> _report = new();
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
    private VesselEditor Ed => Flight.ActiveEditor!;
    private Viewport View => _flow.GetViewport();

    public static DeployDebugCheck? Create(BootFlow flow, string[] args)
    {
        var install = FlowCheckInput.Arg(args, "-install");
        var settings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        if (string.IsNullOrWhiteSpace(install) || string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves))
        {
            GD.PushError("-harness deploy-debug needs -install <dir>, -saves <dir> and -content-settings <file>: it never runs against the player's own settings or games.");
            return null;
        }
        if (!InstallValidator.Validate(install).IsValid)
        {
            GD.PushError($"-install '{install}' is not a valid install folder.");
            return null;
        }
        var check = new DeployDebugCheck { _flow = flow, _outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir() };
        Directory.CreateDirectory(check._outDir);
        Directory.CreateDirectory(saves);
        ContentRootSettingsStore.Save(ContentRootSettings.WithInstall(install), settings);
        check._report["savesRoot"] = Path.GetFullPath(saves);
        check._report["contentSettingsFile"] = Path.GetFullPath(settings);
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
        Sample(delta);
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
            GD.PushError($"[Periapsis.Godot] deploy-debug step {_index} failed: {ex}");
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

    /// <summary>A screenshot of what is on screen <i>now</i>: it waits a few frames first, because the saved picture is the last frame drawn.</summary>
    private void ShotAfter(string name)
    {
        DoThenWait(() => { }, 4);
        Do(() => Shot(name));
    }

    private void Shot(string name) => _flow.SaveShot(Path.Combine(_outDir, "deploy-debug-" + name));

    private static void Press(BaseButton? button) => button?.EmitSignal(BaseButton.SignalName.Pressed);

    private string InstallCraft(string folder, string name) => Path.Combine(_flow.InstallRoot, "Ships", folder, name + ".craft");

    /// <summary>The per-frame hook of a step that needs samples while it waits (the ascent, the orbit's tracking).</summary>
    private Action<double>? _sampler;

    private void Sample(double delta) => _sampler?.Invoke(delta);

    // ---- the script --------------------------------------------------------------------------------------------------------------

    private void BuildSteps()
    {
        // The start menu: the counter is off, then turned on in a corner.
        _steps.Add(() =>
        {
            if (_menu is null || _frames < 6)
                return false;
            CheckFpsOffByDefault();
            _flow.Settings.SetGraphics(_flow.Settings.Graphics.WithShowFps(true).WithFpsCorner(GodotGraphicsSettings.FpsCornerTopRight));
            return true;
        });
        WaitSeconds(0.6);
        Do(() => CheckFpsShown("menu", GodotGraphicsSettings.FpsCornerTopRight));
        Do(() => Shot("menu-fps.png"));
        Do(() =>
        {
            var folder = new GameFolder(_flow.SavesRoot);
            _menu!.CreateGame(GameName);
            _report["gameSlug"] = folder.FindGameByName(GameName)!.Slug;
        });
        WaitUntil(() => _flow.Flight is { HubActive: true, Site.Done: true, TerrainSettled: true }, 420, "the hub");
        Do(() => CheckFpsShown("hub", GodotGraphicsSettings.FpsCornerTopRight));

        // Request 7: Escape in the hub opens the pause menu (Resume, Save, Settings, Debug, Main menu, Quit), and again closes it.
        DoThenWait(() => { FlowCheckInput.Key(Key.Escape, true); FlowCheckInput.Key(Key.Escape, false); }, 4);
        Do(() =>
        {
            var menu = _flow.Flight!.OpenPauseMenuWindow;
            _report["hubPauseMenu"] = new Dictionary<string, object?>
            {
                ["open"] = menu is not null, ["resume"] = menu?.ResumeButton is not null, ["settings"] = menu?.SettingsButton is not null, ["quit"] = menu?.QuitButton is not null,
                ["mainMenu"] = menu?.MainMenuButton is not null, ["spaceCentreEntry"] = menu?.SpaceCentreButton is not null, ["settingsWindowOpen"] = _flow.Flight.OpenSettingsWindow is not null,
                ["entries"] = menu?.FindChildren("*", "Button", true, false).Select(n => n.Name.ToString()).ToArray(),
            };
            Check(menu is not null && _flow.Flight.OpenSettingsWindow is null, "Escape in the hub must open the pause menu, not the settings window");
            Check(menu?.QuitButton is not null && menu.SettingsButton is not null && menu.SpaceCentreButton is null, "the hub's menu has Settings and Quit and no Space Centre entry");
            Check(menu?.FindChild("Save", true, false) is not null && menu.FindChild("Debug", true, false) is not null, "the hub's menu has Save and Debug entries");
            Check(_flow.Flight.HubActive, "the hub stays up behind its menu");
        });
        ShotAfter("hub-pause-menu.png");
        DoThenWait(() => Press(_flow.Flight!.OpenPauseMenuWindow?.QuitButton), 3);
        Do(() => Check(_flow.Flight!.OpenPauseMenuWindow?.PromptShown == true, "Quit in the hub asks to save first (plan 324's prompt)"));
        DoThenWait(() => Press(_flow.Flight!.OpenPauseMenuWindow?.CancelButton), 3);
        DoThenWait(() => { FlowCheckInput.Key(Key.Escape, true); FlowCheckInput.Key(Key.Escape, false); }, 4);
        Do(() => Check(_flow.Flight!.OpenPauseMenuWindow is null, "Escape again must close the hub's menu"));

        // Plan 349: Debug window from the pause menu closes the menu (and unpauses): only the debug window stays. Settings from the menu keeps its behaviour (the menu stays behind it).
        DoThenWait(() => { FlowCheckInput.Key(Key.Escape, true); FlowCheckInput.Key(Key.Escape, false); }, 4);
        DoThenWait(() => Press(_flow.Flight!.OpenPauseMenuWindow?.SettingsButton), 4);
        Do(() =>
        {
            var f = _flow.Flight!;
            _report["pauseSettings349"] = new Dictionary<string, object?> { ["settingsOpen"] = f.OpenSettingsWindow is not null, ["menuOpen"] = f.OpenPauseMenuWindow is not null };
            Check(f.OpenSettingsWindow is not null, "Settings from the pause menu opens the settings window");
        });
        DoThenWait(() => _flow.Flight!.CloseSettings(), 3);
        Do(() =>
        {
            var f = _flow.Flight!;
            _report["pauseSettingsClosed349"] = new Dictionary<string, object?> { ["settingsOpen"] = f.OpenSettingsWindow is not null, ["menuOpen"] = f.OpenPauseMenuWindow is not null };
            if (f.OpenPauseMenuWindow is null)
                { FlowCheckInput.Key(Key.Escape, true); FlowCheckInput.Key(Key.Escape, false); }
        });
        DoThenWait(() => { }, 4);
        DoThenWait(() => Press(_flow.Flight!.OpenPauseMenuWindow?.FindChild("Debug", true, false) as Button), 4);
        Do(() =>
        {
            var f = _flow.Flight!;
            _report["pauseDebug349"] = new Dictionary<string, object?> { ["menuOpen"] = f.OpenPauseMenuWindow is not null, ["debugOpen"] = f.OpenDebugWindow is not null, ["paused"] = f.Paused };
            Check(f.OpenPauseMenuWindow is null && f.OpenDebugWindow is not null && !f.Paused, "Debug from the pause menu closes the menu, unpauses and leaves only the debug window");
            f.CloseDebug();
        });

        AddHubSpinSteps();
        AddEditorSteps();
        AddFlightSteps();
        AddFpsSteps();
    }

    // ---- request 8: the hub camera follows the body's spin ------------------------------------------------------------------------------

    private string _spinLandmark = "";
    private Vector2 _spinBefore;
    private double _spinUtBefore;

    private Vector2? LandmarkPixel()
    {
        var site = _flow.Flight!.Site;
        return site?.FacilityCentre(_spinLandmark) is { } centre ? _flow.Flight.FlightCamera!.UnprojectPosition(centre) : null;
    }

    /// <summary>Two and a half hours of the body's spin pass (the session stepped on rails): a facility away from the orbit target must stay where it is on screen.</summary>
    private void AddHubSpinSteps()
    {
        Do(() =>
        {
            var site = _flow.Flight!.Site!;
            var flag = site.FacilityCentre("FlagPole") ?? default;
            _spinLandmark = site.BuiltFacilityNames.Where(n => n != "FlagPole" && site.FacilityCentre(n) is not null)
                .OrderByDescending(n => (site.FacilityCentre(n)!.Value - flag).Length()).Where(n => (site.FacilityCentre(n)!.Value - flag).Length() < 400).FirstOrDefault() ?? "";
            Check(_spinLandmark.Length > 0, "the hub must have a facility to track");
            _spinBefore = LandmarkPixel() ?? default;
            _spinUtBefore = _flow.Flight.Session!.UniversalTime;
        });
        ShotAfter("hub-before-warp.png");
        DoThenWait(() =>
        {
            var session = _flow.Flight!.Session!;
            session.Frozen = false;
            try { session.Step(2.4 * 3600.0, 1e5); } finally { session.Frozen = true; }
        }, 6);
        ShotAfter("hub-after-warp.png");
        Do(() =>
        {
            var after = LandmarkPixel() ?? default;
            var moved = (after - _spinBefore).Length();
            _report["hubSpin"] = new Dictionary<string, object?> { ["landmark"] = _spinLandmark, ["before"] = new[] { _spinBefore.X, _spinBefore.Y }, ["after"] = new[] { after.X, after.Y }, ["pixelsMoved"] = moved, ["secondsPassed"] = _flow.Flight!.Session!.UniversalTime - _spinUtBefore };
            Check(_flow.Flight.Session!.UniversalTime - _spinUtBefore > 2 * 3600, "the warp must pass hours");
            Check(moved < 40.0, $"the space centre must stay still on screen through a warp (a facility moved {moved:F1} px of 1152; unfixed it swings by hundreds)");
        });
    }

    // ---- bookkeeping -------------------------------------------------------------------------------------------------------------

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
        _sampler = null;
        if (_launchTimeline.Count > 0)
            _report["launchTimeline(UT,vessels,parts,impact,burn)"] = _launchTimeline.ToArray();
        if (_ascent.Count > 0)
            _report["ascentSamples(UT,kPa,speed,parts)"] = _ascent.Take(120).ToArray();
        _report["totalSeconds"] = Math.Round(_seconds, 1);
        _report["failures"] = _failures.ToArray();
        _report["passed"] = _failures.Count == 0;
        File.WriteAllText(Path.Combine(_outDir, "harness-deploy-debug.json"), JsonSerializer.Serialize(_report, new JsonSerializerOptions { WriteIndented = true, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals }));
        GD.Print($"[Periapsis.Godot] deploy-debug scenario {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }

    // ---- the frame-rate counter ----------------------------------------------------------------------------------------------------

    private void CheckFpsOffByDefault()
    {
        var fps = _flow.Fps;
        _report["fpsDefaultVisible"] = fps?.Visible;
        Check(fps is not null && !fps.Visible, "the frame-rate counter must be off by default");
        Check(!_flow.Settings.Graphics.ShowFps, "the stored setting must be off by default");
    }

    /// <summary>The counter shows a number, sits in the corner it was given and lies inside the window.</summary>
    private void CheckFpsShown(string scene, int corner)
    {
        var fps = _flow.Fps!;
        var rect = fps.Pill.GetGlobalRect();
        var window = View.GetVisibleRect().Size;
        var right = corner is GodotGraphicsSettings.FpsCornerTopRight or GodotGraphicsSettings.FpsCornerBottomRight;
        var bottom = corner is GodotGraphicsSettings.FpsCornerBottomLeft or GodotGraphicsSettings.FpsCornerBottomRight;
        var inside = rect.Position.X >= -0.5f && rect.Position.Y >= -0.5f && rect.End.X <= window.X + 0.5f && rect.End.Y <= window.Y + 0.5f;
        var inCorner = (right ? rect.GetCenter().X > window.X * 0.5f : rect.GetCenter().X < window.X * 0.5f)
                       && (bottom ? rect.GetCenter().Y > window.Y * 0.5f : rect.GetCenter().Y < window.Y * 0.5f);
        var textOk = Regex.IsMatch(fps.Text, @"^\d+ FPS$");
        var number = textOk ? int.Parse(fps.Text.Split(' ')[0]) : -1;
        _report["fps-" + scene] = new Dictionary<string, object?>
        {
            ["visible"] = fps.Visible, ["text"] = fps.Text, ["corner"] = fps.Corner, ["rect"] = new[] { rect.Position.X, rect.Position.Y, rect.Size.X, rect.Size.Y },
            ["window"] = new[] { window.X, window.Y }, ["inside"] = inside, ["inCorner"] = inCorner,
        };
        Check(fps.Visible, $"{scene}: the counter must be shown");
        Check(textOk && number > 0, $"{scene}: the counter must read a positive 'N FPS', reads '{fps.Text}'");
        Check(inside && inCorner, $"{scene}: the counter must sit inside the window in corner {corner}");
        Check(fps.Corner == corner, $"{scene}: the counter's corner must be {corner}, is {fps.Corner}");
    }

    /// <summary>The four corners through the stored setting, then the settings window's own buttons in flight.</summary>
    private void AddFpsSteps()
    {
        for (var corner = 0; corner < 4; corner++)
        {
            var c = corner;
            DoThenWait(() => _flow.Settings.SetGraphics(_flow.Settings.Graphics.WithShowFps(true).WithFpsCorner(c)), 8);
            Do(() => CheckFpsShown("flight-corner" + c, c));
            Do(() => Shot("fps-corner" + c + ".png"));
        }
        // The settings window: Graphics page, the Off button, then On, then a corner.
        DoThenWait(() => Flight.OpenSettings(), 4);
        DoThenWait(() => Press(Flight.OpenSettingsWindow!.TabFor("graphics")), 3);
        DoThenWait(() => Press(Flight.OpenSettingsWindow!.Graphics.FpsRow.GetChild<Button>(0)), 6);
        Do(() =>
        {
            _report["fpsAfterOffButton"] = _flow.Fps!.Visible;
            Check(!_flow.Fps.Visible && !_flow.Settings.Graphics.ShowFps, "the Off button of the settings page must hide the counter and store it");
        });
        DoThenWait(() => Press(Flight.OpenSettingsWindow!.Graphics.FpsRow.GetChild<Button>(1)), 6);
        DoThenWait(() => Press(Flight.OpenSettingsWindow!.Graphics.FpsCornerRow.GetChild<Button>(2)), 6);
        Do(() =>
        {
            Check(_flow.Fps!.Visible && _flow.Settings.Graphics.FpsCorner == GodotGraphicsSettings.FpsCornerBottomLeft, "the On button and the Bottom left button must show the counter bottom left");
            CheckFpsShown("settings-buttons", GodotGraphicsSettings.FpsCornerBottomLeft);
        });
        Do(() => Shot("settings-fps.png"));
        DoThenWait(() => Flight.CloseSettings(), 3);
        // The counter is a setting of the player: the stored file says so, and a fresh read agrees.
        Do(() =>
        {
            var reread = GameSettingsStore.Load(_flow.Settings.Path);
            var g = GodotGraphicsSettings.FromHead(reread.HeadSection(GodotGraphicsSettings.HeadName));
            _report["fpsStored"] = new object[] { g.ShowFps, g.FpsCorner };
            Check(g.ShowFps && g.FpsCorner == GodotGraphicsSettings.FpsCornerBottomLeft, "the stored settings file must carry the counter's choice");
        });
    }
}
