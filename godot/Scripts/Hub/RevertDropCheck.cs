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
using Periapsis.Sim.Career;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>revert-drop</c> scenario (plan 619): "Revert to launch once put the craft high above the runway and it fell". A game is made in the start menu (<c>-career</c>: a Career game with every
/// building at level 1, so the strip is the level-1 one and the pad is relocated; else Sandbox at level 3), a plane is launched on the runway and a rocket on the pad, and each is then reverted through the
/// pause menu's buttons after: nothing, a few seconds of throttle, time warp, the map, and a visit to the space centre and back. After every launch and revert the radar altitude is read from the first
/// frame and for a few seconds; the report holds the spawn height, the rest height and the fall of each. A revert whose spawn height differs from the fresh launch's by more than half a metre fails.
/// Writes <c>harness-revert-drop.json</c>. Arguments as <c>pause</c>: <c>-install</c>, <c>-saves</c>, <c>-content-settings</c> (never the player's own), <c>-out</c>.
/// </summary>
public sealed partial class RevertDropCheck : Node, IBootFlowCheck
{
    public const string Scenario = "revert-drop";

    private const double Timeout = 900.0;
    private const double WatchSeconds = 5.0;
    private const double HeightToleranceMetres = 0.5;

    private readonly List<Func<bool>> _steps = new();
    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();
    private readonly List<Dictionary<string, object?>> _rows = new();
    private BootFlow _flow = null!;
    private string _outDir = "";
    private StartMenu? _menu;
    private bool _career;
    private int _level = 2;
    private int _index;
    private int _frames;
    private double _stepSeconds;
    private double _seconds;
    private bool _done;
    private bool _stepStarted;
    private int _revertsBefore;

    // The watch of the last launch or revert.
    private double _watchFirst = double.NaN;
    private double _watchLast = double.NaN;
    private double _watchMax = double.NaN;
    private double _watchMin = double.NaN;
    private double _watchSeconds;
    private bool _watchLanded;
    private readonly Dictionary<string, double> _baseline = new();

    private Boot Flight => _flow.Flight!;

    public static RevertDropCheck? Create(BootFlow flow, string[] args)
    {
        var install = FlowCheckInput.Arg(args, "-install");
        var settings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        if (string.IsNullOrWhiteSpace(install) || string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves))
        {
            GD.PushError("-harness revert-drop needs -install <dir>, -saves <dir> and -content-settings <file>: it never runs against the player's own settings or games.");
            return null;
        }
        if (!InstallValidator.Validate(install).IsValid)
        {
            GD.PushError($"-install '{install}' is not a valid install folder.");
            return null;
        }
        var check = new RevertDropCheck
        {
            _flow = flow,
            _outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir(),
            _career = args.Any(a => string.Equals(a, "-career", StringComparison.OrdinalIgnoreCase)),
        };
        if (int.TryParse(FlowCheckInput.Arg(args, "-level"), out var level))
            check._level = level;
        check._report["careerLevel"] = check._level;
        Directory.CreateDirectory(check._outDir);
        Directory.CreateDirectory(saves);
        ContentRootSettingsStore.Save(ContentRootSettings.WithInstall(install), settings);
        check._report["career"] = check._career;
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
            GD.PushError($"[Periapsis.Godot] revert-drop step {_index} failed: {ex}");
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

    private static void Press(BaseButton? button) => button?.EmitSignal(BaseButton.SignalName.Pressed);

    private static void PressEscape()
    {
        FlowCheckInput.Key(Key.Escape, true);
        FlowCheckInput.Key(Key.Escape, false);
    }

    private string InstallCraft(string folder, string name) => Path.Combine(_flow.InstallRoot, "Ships", folder, name + ".craft");

    private static void Tap(Key key) => FlowCheckInput.Key(key, true);

    private static void Release(Key key) => FlowCheckInput.Key(key, false);

    /// <summary>Samples the primary vessel's radar altitude every frame for <see cref="WatchSeconds"/>, from the first frame after the step starts; the row is added to the report.</summary>
    private void Watch(string label, string kind)
    {
        _steps.Add(() =>
        {
            var session = Flight.Session!;
            if (!_stepStarted)
            {
                _stepStarted = true;
                _watchFirst = _watchLast = _watchMax = _watchMin = double.NaN;
                _watchSeconds = 0;
            }
            if (session.TryGetPrimaryAltitudes(out var radar, out _))
            {
                if (double.IsNaN(_watchFirst))
                    _watchFirst = _watchMax = _watchMin = radar;
                _watchLast = radar;
                _watchMax = Math.Max(_watchMax, radar);
                _watchMin = Math.Min(_watchMin, radar);
                _watchLanded = session.IsLanded;
            }
            _watchSeconds += 1.0 / 60.0;
            if (_stepSeconds < WatchSeconds)
                return false;
            var row = new Dictionary<string, object?>
            {
                ["label"] = label, ["kind"] = kind, ["site"] = session.PrimaryLaunchSite, ["spawnRadarM"] = Math.Round(_watchFirst, 3), ["restRadarM"] = Math.Round(_watchLast, 3),
                ["maxRadarM"] = Math.Round(_watchMax, 3), ["fallM"] = Math.Round(_watchFirst - _watchLast, 3), ["landedAtEnd"] = _watchLanded,
                ["padRadiusM"] = Math.Round(session.PadBodyFixedPosition.Magnitude, 3), ["runwayMarkers"] = session.RunwayMarkers is not null, ["ut"] = Math.Round(session.UniversalTime, 1),
            };
            _rows.Add(row);
            if (kind == "launch")
            {
                _baseline[label.Split(':')[0]] = _watchFirst;
            }
            else if (_baseline.TryGetValue(label.Split(':')[0], out var fresh))
            {
                var diff = _watchFirst - fresh;
                row["spawnVsFreshM"] = Math.Round(diff, 3);
                Check(Math.Abs(diff) <= HeightToleranceMetres, $"{label}: spawn height {_watchFirst:F2} m differs from the fresh launch's {fresh:F2} m by {diff:F2} m");
            }
            return true;
        });
    }

    private void Launch(string craft, CraftFacility facility, string folder, SpawnSite site, string label)
    {
        DoThenWait(() => Check(Flight.LaunchCraftAt(InstallCraft(folder, craft), facility, site), $"{label}: the launch must go through"), 1);
        WaitUntil(() => Flight is { HubActive: false, Session.VesselCount: 1 }, 60, "the launch");
        Watch(label, "launch");
    }

    private void Revert(string label)
    {
        DoThenWait(() =>
        {
            _revertsBefore = Flight.RevertCount;
            PressEscape();
        }, 3);
        DoThenWait(() => Press(Flight.OpenPauseMenuWindow?.RevertToLaunchButton), 3);
        DoThenWait(() => Press(Flight.RevertConfirm?.ConfirmButton), 1);
        WaitUntil(() => Flight.RevertCount > _revertsBefore, 30, "the revert");
        Watch(label, "revert");
    }

    /// <summary>Full throttle and the first stage for <paramref name="seconds"/>, then the throttle is cut.</summary>
    private void Fly(double seconds)
    {
        DoThenWait(() =>
        {
            Tap(Key.Z);
            Tap(Key.Space);
        }, 4);
        DoThenWait(() => Release(Key.Space), 2);
        WaitSeconds(seconds);
        DoThenWait(() =>
        {
            Release(Key.Z);
            Tap(Key.X);
        }, 4);
        DoThenWait(() => Release(Key.X), 2);
    }

    private void WarpFor(double seconds, double rate)
    {
        DoThenWait(() => Flight.FlightKeys?.RequestWarp(rate), 2);
        Do(() => _report["warpGranted" + _rows.Count] = Flight.FlightKeys?.Warp);
        WaitSeconds(seconds);
    }

    private void MapAndBack()
    {
        DoThenWait(() =>
        {
            Tap(Key.M);
            Release(Key.M);
        }, 5);
        WaitSeconds(2.0);
        DoThenWait(() =>
        {
            Tap(Key.M);
            Release(Key.M);
        }, 5);
        WaitSeconds(1.0);
    }

    private void SpaceCentreAndLaunchAgain(string craft, CraftFacility facility, string folder, SpawnSite site, string label)
    {
        DoThenWait(PressEscape, 3);
        DoThenWait(() => Press(Flight.OpenPauseMenuWindow?.SpaceCentreButton), 6);
        WaitUntil(() => Flight is { HubActive: true }, 30, "the hub");
        WaitSeconds(2.0);
        Launch(craft, facility, folder, site, label);
    }

    private void BuildSteps()
    {
        // A new game: Sandbox, or Career at level 1.
        _steps.Add(() => _menu is not null && _frames >= 6);
        DoThenWait(() =>
        {
            if (_career)
            {
                _menu!.OpenNewGame();
                Press(_menu.ModeButton("Career"));
            }
        }, 3);
        DoThenWait(() =>
        {
            if (_career)
                _menu!.Proceed("Revert drop game");
        }, 3);
        DoThenWait(() => _menu!.CreateGame("Revert drop game"), 2);
        WaitUntil(() => _flow.Flight is { HubActive: true, Site.Done: true, TerrainSettled: true }, 420, "the hub");
        WaitSeconds(1.0);
        Do(() =>
        {
            if (_career)
            {
                Flight.Session!.UnlockAllTech();
                Flight.Session.Funds!.SetBalance(10_000_000.0, FundsReason.Cheat);
            }
            if (_career)
            {
                foreach (var building in FacilityBuildings.All)
                    Flight.Session!.Facilities!.SetLevel(building, _level);
            }
        });
        WaitSeconds(1.0);
        WaitUntil(() => Flight.Site is { Done: true }, 120, "the site after the level change");
        WaitSeconds(2.0);
        Do(() =>
        {
            _report["levels"] = Flight.Session!.Facilities is { } levels ? FacilityBuildings.All.ToDictionary(b => b, b => levels.LevelOf(b)) : null;
        });

        // ---- the runway: Aeris 4A -------------------------------------------------------------------------------------------------
        Launch("Aeris 4A", CraftFacility.Sph, "SPH", SpawnSite.Runway, "plane");
        Revert("plane:revert-at-once");
        Revert("plane:revert-twice");
        Fly(12.0);
        Do(() => _report["planeSpeedAfterFly"] = Flight.Session!.TryGetPrimaryViewSpeed(out var v, out _) ? v : double.NaN);
        Revert("plane:revert-after-throttle");
        WarpFor(6.0, 5.0);
        Revert("plane:revert-during-warp");
        DoThenWait(() => Flight.FlightKeys?.RequestWarp(1.0), 2);
        MapAndBack();
        Revert("plane:revert-after-map");
        Fly(8.0);
        WarpFor(4.0, 10.0);
        MapAndBack();
        Revert("plane:revert-after-fly-warp-map");
        SpaceCentreAndLaunchAgain("Aeris 4A", CraftFacility.Sph, "SPH", SpawnSite.Runway, "plane:after-hub");
        Revert("plane:revert-after-hub");

        // ---- the pad: Kerbal X ----------------------------------------------------------------------------------------------------
        SpaceCentreAndLaunchAgain("Kerbal X", CraftFacility.Vab, "VAB", SpawnSite.Pad, "rocket");
        Revert("rocket:revert-at-once");
        Fly(6.0);
        Revert("rocket:revert-after-throttle");
        WarpFor(6.0, 5.0);
        Revert("rocket:revert-during-warp");
        DoThenWait(() => Flight.FlightKeys?.RequestWarp(1.0), 2);
        MapAndBack();
        Revert("rocket:revert-after-map");
        SpaceCentreAndLaunchAgain("Kerbal X", CraftFacility.Vab, "VAB", SpawnSite.Pad, "rocket:after-hub");
        Revert("rocket:revert-after-hub");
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
        _report["rows"] = _rows;
        _report["totalSeconds"] = Math.Round(_seconds, 1);
        _report["failures"] = _failures.ToArray();
        _report["passed"] = _failures.Count == 0;
        File.WriteAllText(Path.Combine(_outDir, "harness-revert-drop.json"), JsonSerializer.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] revert-drop scenario {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
