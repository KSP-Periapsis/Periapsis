// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Periapsis.Data.Content;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>boot</c> scenario (plan 272): drives the boot flow through the same members a click reaches, a frame apart so the screens render, and writes
/// <c>harness-boot.json</c> plus <c>boot-picker.png</c>, <c>boot-picker-invalid.png</c>, <c>boot-picker-valid.png</c>, <c>boot-menu.png</c>, <c>boot-load.png</c> and
/// <c>boot-flight.png</c> (plan 273: after New Game the picture is the space-centre hub, with no vessel). Arguments: <c>-content-settings &lt;file&gt;</c> (a file that does not exist yet, so no install is remembered) and <c>-saves &lt;dir&gt;</c>
/// (both required: the scenario refuses to run against the player's own settings and games), <c>-pick-install &lt;dir&gt;</c> (the folder entered in the picker),
/// <c>-out &lt;dir&gt;</c>, and either <c>-boot-load &lt;game slug&gt;/&lt;save point&gt;</c> (enter that save through the menu; nothing is seeded) or nothing (two games are
/// seeded, the Load page is read, and New Game is pressed).
/// </summary>
public sealed partial class BootCheck : Node, IBootFlowCheck
{
    public const string Scenario = "boot";

    private const int SettleFrames = 6;
    private const int FlightFrames = 120;
    private const double FlightTimeoutSeconds = 240.0;

    private enum Step { WaitScreen, PickerShot, InvalidShot, ValidShot, MenuShot, LoadShot, PointsShot, FlightWait, Finished }

    private BootFlow _flow = null!;
    private string _outDir = "";
    private string _pickInstall = "";
    private string? _bootLoad;
    private bool _seeded;
    private PathPicker? _picker;
    private StartMenu? _menu;
    private Step _step = Step.WaitScreen;
    private int _frames;
    private double _flightSeconds;
    private readonly Dictionary<string, object?> _report = new();
    private bool _failed;

    /// <summary>Builds the check from the command line; null (with the reason printed) when an argument it needs is missing.</summary>
    public static BootCheck? Create(BootFlow flow, string[] args)
    {
        string? Arg(string name)
        {
            for (var i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return null;
        }

        var settings = Arg("-content-settings");
        var saves = Arg("-saves");
        var pick = Arg("-pick-install");
        if (string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves) || string.IsNullOrWhiteSpace(pick))
        {
            GD.PushError("-harness boot needs -content-settings <file>, -saves <dir> and -pick-install <install folder>: it never runs against the player's own settings or games.");
            return null;
        }
        if (File.Exists(settings) && !string.IsNullOrWhiteSpace(ContentRootSettingsStore.Load(settings).InstallPath))
        {
            GD.PushError("-content-settings already remembers an install; the scenario starts from none. Pass a file that does not exist.");
            return null;
        }
        var check = new BootCheck
        {
            _flow = flow,
            _outDir = Arg("-out") ?? OS.GetUserDataDir(),
            _pickInstall = pick,
            _bootLoad = Arg("-boot-load"),
        };
        Directory.CreateDirectory(check._outDir);
        Directory.CreateDirectory(saves);
        if (check._bootLoad is null)
            check.Seed(new GameFolder(SavesLocation.ResolveForCurrentOs(saves)));
        return check;
    }

    /// <summary>The flow shows a screen: remembers it and starts counting frames for it.</summary>
    public void OnScreen(Control screen)
    {
        if (screen is PathPicker picker)
        {
            _picker = picker;
            _menu = null;
            _step = Step.PickerShot;
            _frames = 0;
            _report["installRememberedAtStart"] = !string.IsNullOrWhiteSpace(ContentRootSettingsStore.Load(_flow.SettingsPath).InstallPath);
            _report["pickerShownFirst"] = true;
        }
        else if (screen is StartMenu menu)
        {
            _menu = menu;
            _picker = null;
            _step = Step.MenuShot;
            _frames = 0;
        }
    }

    public override void _Process(double delta)
    {
        _frames++;
        switch (_step)
        {
            case Step.PickerShot when _frames >= SettleFrames:
                _report["pickerStatusEmpty"] = _picker!.StatusText;
                _report["pickerCanAcceptEmpty"] = _picker.CanAccept;
                _flow.SaveShot(Path.Combine(_outDir, "boot-picker.png"));
                // A folder that exists but holds no GameData.
                _picker.SetPath(_flow.SavesRoot);
                Next(Step.InvalidShot);
                break;
            case Step.InvalidShot when _frames >= SettleFrames:
                _report["invalidCode"] = _picker!.Validation.Code.ToString();
                _report["pickerStatusInvalid"] = _picker.StatusText;
                _report["pickerCanAcceptInvalid"] = _picker.CanAccept;
                _flow.SaveShot(Path.Combine(_outDir, "boot-picker-invalid.png"));
                _picker.SetPath(_pickInstall);
                Next(Step.ValidShot);
                break;
            case Step.ValidShot when _frames >= SettleFrames:
                _report["validCode"] = _picker!.Validation.Code.ToString();
                _report["pickerStatusValid"] = _picker.StatusText;
                _report["pickerCanAcceptValid"] = _picker.CanAccept;
                _flow.SaveShot(Path.Combine(_outDir, "boot-picker-valid.png"));
                // Confirm routes to the menu at once, which tells the check (OnScreen) to count frames for it.
                _step = Step.WaitScreen;
                _picker.Confirm();
                var remembered = ContentRootSettingsStore.Load(_flow.SettingsPath).InstallPath;
                _report["rememberedInstall"] = remembered;
                _report["rememberedMatchesPick"] = remembered is not null
                    && string.Equals(Path.GetFullPath(remembered), Path.GetFullPath(_pickInstall), StringComparison.OrdinalIgnoreCase);
                break;
            case Step.MenuShot when _frames >= SettleFrames:
                _report["continueText"] = _menu!.ContinueText;
                _report["canContinue"] = _menu.CanContinue;
                _flow.SaveShot(Path.Combine(_outDir, "boot-menu.png"));
                _menu.OpenLoad();
                Next(Step.LoadShot);
                break;
            case Step.LoadShot when _frames >= SettleFrames:
                OnLoadPage();
                break;
            case Step.PointsShot when _frames >= SettleFrames:
                OnPointsPage();
                break;
            case Step.FlightWait:
                FlightTick(delta);
                break;
        }
    }

    private void OnLoadPage()
    {
        var menu = _menu!;
        _report["listedGames"] = menu.ListedGames.ToArray();
        // The seeded game that has save points, or the game the load names.
        menu.SelectGame(_bootLoad is null ? SeedWithPoints : _bootLoad.Split('/')[0]);
        Next(Step.PointsShot);
    }

    private void OnPointsPage()
    {
        var menu = _menu!;
        _report["listedSavePoints"] = menu.ListedSavePoints.ToArray();
        if (_bootLoad is null)
        {
            _report["seededGamesPresent"] = _seeded && menu.ListedGames.Count == 2 && menu.ListedGames[0] == SeedEmptyName && menu.ListedGames[1] == SeedWithPointsName;
            _report["seededPointsPresent"] = menu.ListedSavePoints.Count == 2 && menu.ListedSavePoints.Contains(SeedPointA) && menu.ListedSavePoints.Contains(SeedPointB);
        }
        _flow.SaveShot(Path.Combine(_outDir, "boot-load.png"));
        if (_bootLoad is null)
        {
            menu.CreateGame(NewGameName);
        }
        else
        {
            var parts = _bootLoad.Split('/');
            menu.Load(parts[0], parts[1]);
        }
        Next(Step.FlightWait);
    }

    private void Next(Step step)
    {
        _step = step;
        _frames = 0;
    }

    private const string NewGameName = "Boot harness game";
    private const string SeedWithPoints = "alpha-station";
    private const string SeedWithPointsName = "Alpha Station";
    private const string SeedEmptyName = "Beta Base";
    private const string SeedPointA = "launch-pad";
    private const string SeedPointB = "orbit-1";

    private void Seed(GameFolder folder)
    {
        var slug = folder.CreateGame(SeedWithPointsName);
        folder.WriteSavePoint(slug, SeedPointA, "", new GameSave(120.0, 1, "Flight"));
        folder.WriteSavePoint(slug, SeedPointB, "", new GameSave(5400.0, 2, "Flight"));
        folder.CreateGame(SeedEmptyName);
        _seeded = true;
    }

    private void FlightTick(double delta)
    {
        _flightSeconds += delta;
        var flight = _flow.Flight;
        if (flight?.Session is not { } session || _frames < FlightFrames)
        {
            if (_flightSeconds > FlightTimeoutSeconds)
            {
                _report["error"] = "the flight did not come up in time";
                Finish(true);
            }
            return;
        }
        var now = QuickSaveExpectation.Capture(session);
        _report["flightUt"] = now.UniversalTime;
        _report["flightVessels"] = now.VesselCount;
        _report["flightPosition"] = now.VesselCount > 0 ? new[] { now.X, now.Y, now.Z } : null;
        if (flight.Restored is { } restored)
        {
            _report["restoredUt"] = restored.UniversalTime;
            _report["restoredVessels"] = restored.VesselCount;
            _report["restoredPosition"] = restored.VesselCount > 0 ? new[] { restored.X, restored.Y, restored.Z } : null;
        }
        _report["enteredVia"] = _bootLoad is null ? "new game" : "load " + _bootLoad;
        // Plan 273: a new game starts at the space-centre hub (no vessel); a loaded save with a vessel is a flight.
        _report["enteredHub"] = flight.HubActive;
        _report["gamesOnDisk"] = new GameFolder(_flow.SavesRoot).EnumerateGames().Select(g => g.Info.Name).ToArray();
        _flow.SaveShot(Path.Combine(_outDir, "boot-flight.png"));
        Finish(_bootLoad is null ? !(flight.HubActive && now.VesselCount == 0) : now.VesselCount < 1 && !flight.HubActive);
    }

    private void Finish(bool failed)
    {
        _failed = failed || !Passed();
        _report["passed"] = !_failed;
        File.WriteAllText(Path.Combine(_outDir, "harness-boot.json"), JsonSerializer.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] boot scenario {(_failed ? "FAILED" : "passed")}: {_outDir}");
        _step = Step.Finished;
        _flow.GetTree().Quit(_failed ? 1 : 0);
    }

    private bool Passed()
    {
        bool B(string key) => _report.TryGetValue(key, out var v) && v is true;
        if (!B("pickerShownFirst") || B("installRememberedAtStart") || B("pickerCanAcceptEmpty") || B("pickerCanAcceptInvalid") || !B("pickerCanAcceptValid") || !B("rememberedMatchesPick"))
            return false;
        if (!Equals(_report.GetValueOrDefault("invalidCode"), InstallValidationCode.MissingGameData.ToString()))
            return false;
        return _bootLoad is not null || (B("seededGamesPresent") && B("seededPointsPresent") && B("canContinue"));
    }
}
