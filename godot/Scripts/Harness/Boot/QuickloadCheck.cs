// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Godot;
using Periapsis.Data.Content;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>quickload</c> scenario (plan 1657): loads a save point of an existing game in a temporary saves root as the pause menu's Load does, waits for the scene, then presses
/// F9 (the quickload, through <see cref="QuickSave.Load"/>) and waits for the rebuilt scene, then checks Escape opens the pause menu. A load that fails must land on a working
/// scene (the flight the player was in, or the space centre) with the pause menu answering, never a black screen. Arguments: <c>-install</c>, <c>-saves</c>,
/// <c>-content-settings</c> (required, never the player's own), <c>-load-game &lt;slug&gt;</c> (required), <c>-load-point</c> (default <c>quicksave</c>), <c>-out</c>.
/// Writes <c>harness-quickload.json</c>, <c>quickload-first.png</c> and <c>quickload-f9.png</c>.
/// </summary>
public sealed partial class QuickloadCheck : Node, IBootFlowCheck
{
    public const string Scenario = "quickload";

    private const double Timeout = 900.0;
    private const double SceneTimeout = 300.0;

    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();
    private BootFlow _flow = null!;
    private string _outDir = "";
    private string _install = "";
    private string _slug = "";
    private string _point = GameFolder.QuicksaveName;
    private StartMenu? _menu;
    private int _menuShows;
    private int _stage;
    private double _seconds;
    private double _stageSeconds;
    private int _stageFrames;
    private Boot? _old;
    private bool _done;
    private bool _mapBeforeF9;

    public static QuickloadCheck? Create(BootFlow flow, string[] args)
    {
        var install = FlowCheckInput.Arg(args, "-install");
        var settings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        var slug = FlowCheckInput.Arg(args, "-load-game");
        if (string.IsNullOrWhiteSpace(install) || string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves) || string.IsNullOrWhiteSpace(slug))
        {
            GD.PushError("-harness quickload needs -install <dir>, -saves <dir>, -content-settings <file> and -load-game <slug>: it never runs against the player's own settings or games.");
            return null;
        }
        if (!InstallValidator.Validate(install).IsValid)
        {
            GD.PushError($"-install '{install}' is not a valid install folder.");
            return null;
        }
        var check = new QuickloadCheck
        {
            _flow = flow,
            _install = install,
            _slug = slug,
            _point = FlowCheckInput.Arg(args, "-load-point") ?? GameFolder.QuicksaveName,
            _mapBeforeF9 = string.Equals(FlowCheckInput.Arg(args, "-before-f9"), "map", StringComparison.OrdinalIgnoreCase),
            _outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir(),
        };
        Directory.CreateDirectory(check._outDir);
        ContentRootSettingsStore.Save(ContentRootSettings.WithInstall(install), settings);
        check._report["gameSlug"] = slug;
        check._report["savePoint"] = check._point;
        return check;
    }

    public void OnScreen(Control screen)
    {
        if (screen is StartMenu menu)
        {
            _menu = menu;
            _menuShows++;
        }
    }

    /// <summary>A scene the player can use: a flight (or the hub) that is not the one before, fully loaded.</summary>
    private bool SceneUp() => _flow.Flight is { SceneReady: true } f && !ReferenceEquals(f, _old) && f.Session is not null;

    private void Next()
    {
        _stage++;
        _stageSeconds = 0;
        _stageFrames = 0;
    }

    public override void _Process(double delta)
    {
        if (_done)
            return;
        _seconds += delta;
        _stageSeconds += delta;
        _stageFrames++;
        try
        {
            if (_seconds > Timeout)
            {
                Fail($"the scenario timed out at stage {_stage}");
                return;
            }
            Step();
        }
        catch (Exception ex)
        {
            GD.PushError($"[Periapsis.Godot] quickload scenario stage {_stage} failed: {ex}");
            Fail($"stage {_stage} threw {ex.GetType().Name}: {ex.Message}");
        }
    }

    private void Step()
    {
        switch (_stage)
        {
            case 0: // the start menu, then the load the pause menu's Load makes
                if (_menu is null || _stageFrames < 6)
                    return;
                _flow.StartFlight(new BootRequest(_install, _flow.SavesRoot, _slug, _point, null, HudText.LoadedMessage, null, RewindCareer: true));
                Next();
                return;
            case 1:
                if (WaitScene("first load"))
                {
                    Describe("first");
                    _flow.SaveShot(Path.Combine(_outDir, "quickload-first.png"));
                    Next();
                }
                return;
            case 2: // F9 from the loaded scene
                if (_stageSeconds < 3.0)
                    return;
                if (_mapBeforeF9 && _stageFrames < 100000 && _flow.Flight?.MapViewNode is { Active: false } map)
                {
                    map.SetShown(true); // -before-f9 map: F9 pressed with the map open
                    _stageFrames = 100000;
                    return;
                }
                _old = _flow.Flight;
                var quick = _flow.Flight?.Quick;
                Check(quick is not null, "the loaded scene must have a quicksave handler");
                _report["f9Accepted"] = quick?.Load();
                Next();
                return;
            case 3:
                if (WaitScene("quickload"))
                {
                    Describe("f9");
                    // With the injected fault the quickload must fail into the game's space centre, once, never a half-built scene.
                    var faulted = System.Environment.GetEnvironmentVariable("PERIAPSIS_LOAD_FAULT") == "1";
                    _report["loadFailures"] = _flow.LoadFailures;
                    _report["faultInjected"] = faulted;
                    if (faulted)
                        Check(_flow.LoadFailures == 1 && _flow.Flight!.HubActive && _flow.Flight.Request?.Fallback == true, "the failed quickload must land in the game's space centre");
                    else
                        Check(_flow.LoadFailures == 0, "the quickload must not fail");
                    _flow.SaveShot(Path.Combine(_outDir, "quickload-f9.png"));
                    Next();
                }
                return;
            case 4: // Escape opens the pause menu
                if (_stageSeconds < 2.0)
                    return;
                FlowCheckInput.Key(Key.Escape, true);
                FlowCheckInput.Key(Key.Escape, false);
                Next();
                return;
            case 5:
                if (_stageFrames < 4)
                    return;
                Check(_flow.Flight?.Paused == true, "Escape must open the pause menu after the quickload");
                Finish();
                return;
        }
    }

    /// <summary>True when the new scene is up; fails the run when the load went back to the menu or never came up.</summary>
    private bool WaitScene(string what)
    {
        if (SceneUp() && _stageSeconds > 2.0)
            return true;
        if (_flow.Flight is null && _menuShows > 1)
        {
            Fail($"the {what} went back to the start menu");
            return false;
        }
        if (_stageSeconds > SceneTimeout)
            Fail($"timed out waiting for the scene after the {what}");
        return false;
    }

    private void Describe(string key)
    {
        var f = _flow.Flight!;
        _report[key + "Hub"] = f.HubActive;
        _report[key + "Vessels"] = f.Session?.VesselCount;
        _report[key + "HasVessel"] = f.Vessel is not null;
        _report[key + "Seconds"] = Math.Round(_seconds, 1);
        _report[key + "LoadError"] = f.Request?.LoadError;
    }

    private void Check(bool ok, string what)
    {
        if (!ok)
            _failures.Add(what);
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
        _report["totalSeconds"] = Math.Round(_seconds, 1);
        _report["failures"] = _failures.ToArray();
        _report["passed"] = _failures.Count == 0;
        File.WriteAllText(Path.Combine(_outDir, "harness-quickload.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] quickload scenario {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
