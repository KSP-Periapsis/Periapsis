// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Periapsis.Data.Content;
using Periapsis.Data.Craft;
using Periapsis.Sim.Career;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>career-ui</c> scenario (plan 427, career step 13): a new Career game, played through the controls, looked at screen by screen. The career bar in the space centre (values, the change deltas in
/// the gain and loss colours, the reputation arrow and log, the converting marker with the strategies as its tooltip); every career window (Mission Control, R&amp;D, the science archive, Administration, the
/// Astronaut Complex, a building's info panel) opened and checked to lie inside the screen with a header and a close button that closes it; the assembly building (the bar and the limits line between the side
/// panels, the top bar inside the screen, the launch cost with a strategy's discount and its reputation price); the flight (the bar, the launch toast); the recovery summary (one style with the other windows)
/// and its toast in the space centre. Writes <c>harness-career-ui.json</c> and <c>career-ui-*.png</c>. Arguments: <c>-install</c>, <c>-saves</c> and <c>-content-settings</c> are required (never the player's
/// own), <c>-out</c>. Run it at 1280x720 and 1920x1080 (and 3440x1440 for the windows).
/// </summary>
public sealed partial class CareerUiCheck : Node, IBootFlowCheck
{
    public const string Scenario = "career-ui";

    private const string GameName = "Career UI harness career";
    private const double Timeout = 900.0;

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
    private GameFolder _folder = null!;
    private string _slug = "";
    private string _sizeTag = "";

    private Boot Flight => _flow.Flight!;

    public static CareerUiCheck? Create(BootFlow flow, string[] args)
    {
        var install = FlowCheckInput.Arg(args, "-install");
        var settings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        if (string.IsNullOrWhiteSpace(install) || string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves))
        {
            GD.PushError("-harness career-ui needs -install <dir>, -saves <dir> and -content-settings <file>: it never runs against the player's own settings or games.");
            return null;
        }
        if (!InstallValidator.Validate(install).IsValid)
        {
            GD.PushError($"-install '{install}' is not a valid install folder.");
            return null;
        }
        var check = new CareerUiCheck { _flow = flow, _outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir() };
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
            GD.PushError($"[Periapsis.Godot] career-ui scenario step {_index} failed: {ex}");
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

    private void Shot(string name) => _flow.SaveShot(Path.Combine(_outDir, name.Replace(".png", "-" + _sizeTag + ".png")));

    private static void Press(BaseButton? button) => button?.EmitSignal(BaseButton.SignalName.Pressed);

    private void PressEscape()
    {
        FlowCheckInput.Key(Key.Escape, true);
        FlowCheckInput.Key(Key.Escape, false);
    }

    private string InstallCraft(string folder, string name) => Path.Combine(_flow.InstallRoot, "Ships", folder, name + ".craft");

    private double[] _valueXBefore = Array.Empty<double>();

    /// <summary>The left edge of each shown value of the career bar (plan 491's check that a gain does not move them).</summary>
    private static double[] BarValueXs(Control bar) =>
        new[] { "ScienceValue", "FundsValue", "ReputationValue" }.Select(n => bar.FindChild(n, true, false) as Control).Where(c => c is not null && c.IsVisibleInTree()).Select(c => c!.GlobalPosition.X).ToArray();

    private static string Money(double amount) => amount.ToString("N0", CultureInfo.InvariantCulture);
}
