// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Periapsis.Data.Content;
using Periapsis.GodotHead.Ui;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>settings-menu</c> scenario (plan 1488): the main menu's Settings entry opens the same window as in the game, without the window-position reset (a game's layout); a page's Apply / Reset / Clear row is
/// pinned under the scroll area and stays visible with the page scrolled to the top and to the bottom (run it at <c>--resolution 1152x648</c> and <c>1920x1080</c>); a Graphics change applied from the menu
/// is kept when the window is closed and opened again; Change install folder from that window (plan 1787) shows the picker, and Use this folder returns to the menu with the window closed,
/// the menu's own Change install folder button does the same. Arguments: <c>-install</c>, <c>-saves</c>, <c>-content-settings</c>, <c>-game-settings</c> (all required), <c>-out</c>. Writes
/// <c>harness-settings-menu.json</c> and <c>settings-menu-*.png</c>.
/// </summary>
public sealed partial class SettingsMenuCheck : Node, IBootFlowCheck
{
    public const string Scenario = "settings-menu";

    private const double Timeout = 120.0;

    private readonly List<Func<bool>> _steps = new();
    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();
    private BootFlow _flow = null!;
    private string _outDir = "";
    private string _install = "";
    private StartMenu? _menu;
    private int _index;
    private int _frames;
    private double _seconds;
    private double _stepSeconds;
    private bool _done;
    private bool _stepStarted;

    private SettingsWindow? Window => _flow.MenuSettingsWindow;

    public static SettingsMenuCheck? Create(BootFlow flow, string[] args)
    {
        var install = FlowCheckInput.Arg(args, "-install");
        var settings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        var gameSettings = FlowCheckInput.Arg(args, "-game-settings");
        if (string.IsNullOrWhiteSpace(install) || string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves) || string.IsNullOrWhiteSpace(gameSettings))
        {
            GD.PushError("-harness settings-menu needs -install, -saves, -content-settings and -game-settings: it never runs against the player's own settings.");
            return null;
        }
        if (!InstallValidator.Validate(install).IsValid)
        {
            GD.PushError($"-install '{install}' is not a valid install folder.");
            return null;
        }
        var check = new SettingsMenuCheck { _flow = flow, _install = install, _outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir() };
        Directory.CreateDirectory(check._outDir);
        Directory.CreateDirectory(saves);
        ContentRootSettingsStore.Save(ContentRootSettings.WithInstall(install), settings);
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
                Fail("the scenario timed out at step " + _index);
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
            Fail($"step {_index} threw {ex.GetType().Name}: {ex.Message}");
        }
    }

    private void DoThenWait(Action action, int frames = 4) => _steps.Add(() =>
    {
        if (!_stepStarted)
        {
            _stepStarted = true;
            action();
            return false;
        }
        return _frames >= frames;
    });

    private void Check(bool ok, string what)
    {
        if (!ok)
            _failures.Add(what);
    }

    private void Shot(string name) => _flow.SaveShot(Path.Combine(_outDir, name));

    private void FooterVisible(string page, string tag)
    {
        var footer = Window?.FooterFor(page);
        var visible = _flow.GetViewport().GetVisibleRect();
        var inside = footer is not null && footer.IsVisibleInTree() && visible.Encloses(footer.GetGlobalRect()) && (Window?.PanelRect.Encloses(footer.GetGlobalRect()) ?? false);
        _report[tag] = footer is null ? null : footer.GetGlobalRect().ToString();
        Check(inside, $"the {page} page's pinned row must be visible inside the window ({tag})");
    }

    private void BuildSteps()
    {
        DoThenWait(() => _menu!.SettingsButton.EmitSignal(BaseButton.SignalName.Pressed), 6);
        _steps.Add(() =>
        {
            Check(Window is not null, "the main menu's Settings must open the settings window");
            if (Window is null)
                return true;
            Check(!Window.General.ResetWindowsButton.IsInsideTree(), "the main menu's settings must not offer the window-position reset");
            // Plan 1498: the General page's notes wrap, so the window keeps its own width (an unwrapped note made it 1700 pixels wide).
            var generalWidth = Window.General.GetGlobalRect().Size.X;
            _report["generalWidth"] = generalWidth;
            Check(generalWidth <= Mathf.Min(UiTheme.Px(UiTheme.SettingsWidth) + 40f, _flow.GetViewport().GetVisibleRect().Size.X), $"the General page must keep the window's width ({UiTheme.SettingsWidth} px), is {generalWidth}");
            // Plan 1539: no control of the settings window (every page is built, shown or not) shows a raw #PERI_ key.
            var missingKeys = MissingKeyScan.Find(Window);
            _report["missingKeys"] = missingKeys;
            Check(missingKeys.Count == 0, "no control of the settings window may show a raw key: " + string.Join("; ", missingKeys));
            Shot("settings-menu-general.png");
            return true;
        });
        // Every page that has a pinned row, with the page at the top and at the bottom.
        foreach (var (page, tag) in new[] { ("graphics", "graphics"), ("controls", "controls"), ("cache", "cache") })
        {
            DoThenWait(() => Window!.ShowPage(page), 4);
            DoThenWait(() =>
            {
                Window!.PageScroll!.ScrollVertical = 0;
                FooterVisible(page, tag + "Top");
                Shot($"settings-menu-{tag}-top.png");
            }, 3);
            DoThenWait(() => Window!.PageScroll!.ScrollVertical = 100000, 4);
            DoThenWait(() =>
            {
                _report[tag + "ScrollMax"] = Window!.PageScroll!.ScrollVertical;
                FooterVisible(page, tag + "Bottom");
                Shot($"settings-menu-{tag}-bottom.png");
            }, 2);
        }
        // Plan 1500: the wheel over a slider scrolls the page and never moves the slider (every slider in the window is checked for Scrollable too).
        DoThenWait(() => { Window!.ShowPage("graphics"); Window.PageScroll!.ScrollVertical = 0; }, 4);
        DoThenWait(() => Window!.PageScroll!.EnsureControlVisible(Window.Graphics.ShadowDistanceSlider), 3);
        DoThenWait(() =>
        {
            var slider = Window!.Graphics.ShadowDistanceSlider;
            _report["wheelValueBefore"] = slider.Value;
            _report["wheelScrollBefore"] = Window.PageScroll!.ScrollVertical;
            var at = slider.GetGlobalRect().GetCenter();
            for (var i = 0; i < 3; i++)
                FlowCheckInput.Wheel(_flow.GetViewport(), at, up: false);
        }, 4);
        _steps.Add(() =>
        {
            var slider = Window!.Graphics.ShadowDistanceSlider;
            var before = (double)_report["wheelValueBefore"]!;
            _report["wheelValueAfter"] = slider.Value;
            _report["wheelScrollAfter"] = Window.PageScroll!.ScrollVertical;
            Check(Math.Abs(slider.Value - before) < 1e-9, "the wheel over a slider must not change its value");
            Check(Window.PageScroll.ScrollVertical > (int)_report["wheelScrollBefore"]!, "the wheel over a slider must scroll the page");
            var sliders = Window.FindChildren("*", "Slider", true, false);
            _report["wheelSliders"] = sliders.Count;
            foreach (var node in sliders)
                Check(node is Slider { Scrollable: false }, $"every slider in the settings window must ignore the wheel ({node.Name})");
            return true;
        });
        // A change applied from the menu is kept across closing and opening the window.
        DoThenWait(() => Window!.ShowPage("graphics"), 3);
        DoThenWait(() =>
        {
            _report["showFpsBefore"] = _flow.Settings.Graphics.ShowFps;
            Window!.Graphics.Stage(g => g.WithShowFps(!_flow.Settings.Graphics.ShowFps));
            Check(Window.Graphics.ApplyButton.IsVisibleInTree() && !Window.Graphics.ApplyButton.Disabled, "Apply must be enabled with a staged change");
            Window.Graphics.ApplyButton.EmitSignal(BaseButton.SignalName.Pressed);
        }, 3);
        _steps.Add(() =>
        {
            var changed = _flow.Settings.Graphics.ShowFps != (bool)_report["showFpsBefore"]!;
            Check(changed, "Apply must store the change");
            FlowCheckInput.Key(Key.Escape, true);
            FlowCheckInput.Key(Key.Escape, false);
            return true;
        });
        DoThenWait(() => { }, 6);
        _steps.Add(() =>
        {
            Check(Window is null, "Escape must close the settings window");
            _menu!.SettingsButton.EmitSignal(BaseButton.SignalName.Pressed);
            return true;
        });
        DoThenWait(() => Window?.ShowPage("graphics"), 5);
        _steps.Add(() =>
        {
            Check(Window is not null, "the settings window must open again");
            Check(_flow.Settings.Graphics.ShowFps != (bool)_report["showFpsBefore"]!, "the applied change must still be there when the window is opened again");
            Check(Window is not null && !Window.Graphics.Pending, "a reopened Graphics page shows nothing pending");
            Shot("settings-menu-reopened.png");
            return true;
        });
        // Plan 1787: Change install folder in the settings window leaves for the picker; Use this folder returns to the menu with the window closed (the menu must not be
        // drawn over an open settings window). The menu's own Change install folder button takes the same route, and comes back the same way.
        DoThenWait(() =>
        {
            if (Window?.General.FindChild("ChangeInstall", true, false) is BaseButton change)
                change.EmitSignal(BaseButton.SignalName.Pressed);
        }, 6);
        _steps.Add(() =>
        {
            Check(_flow.Screen is PathPicker, "Change install folder in the settings window must show the install folder picker");
            Check(Window is null, "the settings window must close when the picker replaces the menu");
            if (_flow.Screen is PathPicker picker)
            {
                Shot("settings-menu-picker.png");
                picker.SetPath(_install);
            }
            return true;
        });
        DoThenWait(() => AcceptPicker(), 6);
        _steps.Add(() =>
        {
            Check(_flow.Screen is StartMenu, "Use this folder must return to the main menu");
            Check(Window is null, "the settings window must stay closed on the menu after the picker");
            Check(!HasSettingsWindow(_flow), "no settings window may be left in the scene after the picker");
            Shot("settings-menu-after-picker.png");
            return true;
        });
        DoThenWait(() =>
        {
            if (_menu?.FindChildren("*", "Button", true, false).OfType<Button>().FirstOrDefault(b => b.Text == Periapsis.Data.Localization.OwnText.Get("#PERI_menu_change_install")) is { } button)
                button.EmitSignal(BaseButton.SignalName.Pressed);
        }, 6);
        _steps.Add(() =>
        {
            Check(_flow.Screen is PathPicker, "the main menu's Change install folder must show the install folder picker");
            Shot("settings-menu-menu-picker.png");
            return true;
        });
        DoThenWait(() => AcceptPicker(), 6);
        _steps.Add(() =>
        {
            Check(_flow.Screen is StartMenu, "Use this folder from the menu's picker must return to the main menu");
            Check(!HasSettingsWindow(_flow), "no settings window may appear on the menu after the menu's picker");
            return true;
        });
    }

    private void AcceptPicker()
    {
        if (_flow.Screen is not PathPicker picker)
            return;
        Check(picker.CanAccept, "the picker must accept the install folder");
        picker.Confirm();
    }

    private static bool HasSettingsWindow(Node node) => node is SettingsWindow || node.GetChildren().Any(HasSettingsWindow);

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
        _report["visible"] = _flow.GetViewport().GetVisibleRect().Size.ToString();
        _report["failures"] = _failures.ToArray();
        _report["passed"] = _failures.Count == 0;
        File.WriteAllText(Path.Combine(_outDir, "harness-settings-menu.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] settings-menu scenario {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
