// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Periapsis.Data.Content;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>loaded-idle</c> scenario: loads a save point of an existing game (a temporary saves root, as the pause menu's Load does), lets the scene settle, then plays the player's own loop
/// with no input for <c>-idle-seconds</c> (default 40) of real time, and writes <c>loaded-idle.json</c>: every frame the physics clock called slowed or stretched with its real delta, every change of
/// the physics rate with its reasons, the frame-time percentiles, the collections and (with <c>PERIAPSIS_FRAME_PROF=1</c>) the hitch lines and the scope totals. Arguments: <c>-install</c>, <c>-saves</c>,
/// <c>-content-settings</c>, <c>-load-game &lt;slug&gt;</c> (required), <c>-load-point</c> (default <c>quicksave</c>), <c>-out</c>. Meant for a hunt for periodic stutter in a loaded game.
/// </summary>
public sealed partial class LoadedIdleCheck : Node, IBootFlowCheck
{
    public const string Scenario = "loaded-idle";

    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();
    private readonly List<string> _redFrames = new();
    private readonly List<double> _wallMs = new();
    private BootFlow _flow = null!;
    private string _outDir = "", _install = "", _slug = "", _point = GameFolder.QuicksaveName;
    private StartMenu? _menu;
    private int _stage, _frames, _gc0, _gc1, _gc2;
    private double _seconds, _stageSeconds, _idleSeconds = 40.0, _settleSeconds = 10.0;
    private long _lastUsec;
    private int _redCount, _stretchCount, _rateChanges;
    private double _lastRate;
    private bool _done, _backpack, _tabSent, _tabReleased;

    // Plan 2138: -cycle-backpack runs three phases of -idle-seconds each: the backpack (KIS's inventory window) closed, opened by the player's Tab,
    // then closed again by Tab. Each phase keeps its own wall times and its own profile scopes (PERIAPSIS_FRAME_PROF=1).
    // -cycle-container: the container's own window (the part button's event, KisFlightOpenWindow/CloseWindow) instead of the backpack; -cycles N repeats open and close.
    private readonly List<string> _phaseNames = new();
    private string _containerId = "";
    private bool _cycle, _container, _releasePending;
    private int _phase = -1, _phaseWallStart;
    private double _phaseStartSec, _releaseAtSec;
    private long _phaseRenders0;
    private double _phaseRenderMs0;
    private readonly Dictionary<string, object?> _phases = new();

    public static LoadedIdleCheck? Create(BootFlow flow, string[] args)
    {
        var install = FlowCheckInput.Arg(args, "-install");
        var settings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        var slug = FlowCheckInput.Arg(args, "-load-game");
        if (string.IsNullOrWhiteSpace(install) || string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves) || string.IsNullOrWhiteSpace(slug))
        {
            GD.PushError("-harness loaded-idle needs -install, -saves, -content-settings and -load-game: it never runs against the player's own settings or games.");
            return null;
        }
        var check = new LoadedIdleCheck
        {
            _flow = flow, _install = install, _slug = slug,
            _point = FlowCheckInput.Arg(args, "-load-point") ?? GameFolder.QuicksaveName,
            _outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir(),
        };
        if (double.TryParse(FlowCheckInput.Arg(args, "-idle-seconds"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var idle) && idle > 0)
            check._idleSeconds = idle;
        if (double.TryParse(FlowCheckInput.Arg(args, "-settle-seconds"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var settle) && settle >= 0)
            check._settleSeconds = settle;
        check._backpack = args.Contains("-open-backpack");
        check._container = args.Contains("-cycle-container");
        check._cycle = check._container || args.Contains("-cycle-backpack");
        var cycles = 1;
        if (int.TryParse(FlowCheckInput.Arg(args, "-cycles"), out var cycleCount) && cycleCount > 0)
            cycles = cycleCount;
        check._phaseNames.Add("closed-0");
        for (var i = 1; i <= cycles; i++)
        {
            check._phaseNames.Add("open-" + i);
            check._phaseNames.Add("closed-" + i);
        }
        // Frame times mean something only when the frame rate is not held at the display's refresh (plan 2138: the measured bug is in ms per frame).
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Directory.CreateDirectory(check._outDir);
        ContentRootSettingsStore.Save(ContentRootSettings.WithInstall(install), settings);
        return check;
    }

    public void OnScreen(Control screen)
    {
        if (screen is StartMenu menu)
            _menu = menu;
    }

    private Boot? Flight => _flow.Flight;
    private DemoFreePlaySession? Session => Flight?.Session;

    public override void _Process(double delta)
    {
        if (_done)
            return;
        _seconds += delta;
        _stageSeconds += delta;
        try
        {
            if (_seconds > 900)
            {
                _failures.Add("timed out at stage " + _stage);
                Finish();
                return;
            }
            Step();
        }
        catch (Exception ex)
        {
            _failures.Add($"stage {_stage} threw {ex.GetType().Name}: {ex.Message}");
            Finish();
        }
    }

    private void Step()
    {
        var f = Flight;
        switch (_stage)
        {
            case 0:
                if (_menu is null || ++_frames < 6)
                    return;
                _flow.StartFlight(new BootRequest(_install, _flow.SavesRoot, _slug, _point, null, HudText.LoadedMessage, null, RewindCareer: true));
                _stage = 1;
                _stageSeconds = 0;
                return;
            case 1:
                if (f is not { SceneReady: true } || Session is null || _stageSeconds < _settleSeconds)
                    return;
                if (_backpack && !_tabSent)
                {
                    // The player's own key: the backpack key (Tab) opens KIS's window on the person.
                    _tabSent = true;
                    FlowCheckInput.PhysicalKey(Key.Tab, Key.Tab, true);
                    _stageSeconds = _settleSeconds - 0.3;
                    return;
                }
                if (_backpack && !_tabReleased)
                {
                    FlowCheckInput.PhysicalKey(Key.Tab, Key.Tab, false);
                    _tabReleased = true;
                    _stageSeconds = _settleSeconds - 4.0;
                    return;
                }
                // The measuring window starts here: the load's hitches are not the idle loop.
                if (PerfLog.Profiling)
                    Periapsis.Sim.Diagnostics.FrameProfiler.RestartWindow(60);
                _gc0 = GC.CollectionCount(0);
                _gc1 = GC.CollectionCount(1);
                _gc2 = GC.CollectionCount(2);
                _lastRate = Session.PhysicsRateHz;
                _lastUsec = (long)Time.GetTicksUsec();
                _stage = 2;
                _stageSeconds = 0;
                _frames = 0;
                if (_cycle)
                {
                    _phase = 0;
                    _phaseStartSec = 0;
                    _phaseWallStart = _wallMs.Count;
                    StartPhaseCounters();
                }
                return;
            case 2:
                Sample();
                if (_cycle)
                {
                    CycleStep();
                    return;
                }
                if (_stageSeconds >= _idleSeconds)
                {
                    _flow.SaveShot(Path.Combine(_outDir, "loaded-idle.png"));
                    Finish();
                }
                return;
        }
    }

    private void CycleStep()
    {
        if (_releasePending)
        {
            // The player holds the key for a moment (as -open-backpack does); a one-frame press is not a key press to KIS.
            if (_stageSeconds < _releaseAtSec)
                return;
            FlowCheckInput.PhysicalKey(Key.Tab, Key.Tab, false);
            _releasePending = false;
            return;
        }
        if (_stageSeconds - _phaseStartSec < _idleSeconds)
            return;
        EndPhase();
        _phase++;
        if (_phase >= _phaseNames.Count)
        {
            _flow.SaveShot(Path.Combine(_outDir, "loaded-idle.png"));
            Finish();
            return;
        }
        if (_container)
            ToggleContainer(_phaseNames[_phase].StartsWith("open", StringComparison.Ordinal));
        else
        {
            // The player's own key toggles KIS's backpack window at every change of phase.
            FlowCheckInput.PhysicalKey(Key.Tab, Key.Tab, true);
            _releasePending = true;
            _releaseAtSec = _stageSeconds + 0.3;
        }
        _phaseStartSec = _stageSeconds;
        _phaseWallStart = _wallMs.Count;
        StartPhaseCounters();
    }

    /// <summary>The container's own window: the part button's event, the game's toggle, only when the window's state is the other one (both are checked by the provider).</summary>
    private void ToggleContainer(bool open)
    {
        if (ExternalModules.Provider is not Periapsis.ModHost.Native.NativeModuleProvider provider)
        {
            _failures.Add("no native provider to open the container");
            return;
        }
        if (_containerId.Length == 0)
            _containerId = provider.KisFlightContainerIds().FirstOrDefault() ?? "";
        if (_containerId.Length == 0)
        {
            _failures.Add("no KIS container in the flight");
            return;
        }
        if (open)
            provider.KisFlightOpenWindow(_containerId);
        else
            provider.KisFlightCloseWindow(_containerId);
    }

    private void StartPhaseCounters()
    {
        if (ExternalModules.Provider is Periapsis.ModHost.Native.NativeModuleProvider provider)
        {
            _phaseRenders0 = provider.CameraRenderCount;
            _phaseRenderMs0 = provider.CameraRenderMilliseconds;
        }
        if (PerfLog.Profiling)
            Periapsis.Sim.Diagnostics.FrameProfiler.RestartWindow(5);
    }

    private void EndPhase()
    {
        var walls = _wallMs.Skip(_phaseWallStart).ToList();
        var renders = 0L;
        var renderMs = 0.0;
        if (ExternalModules.Provider is Periapsis.ModHost.Native.NativeModuleProvider provider)
        {
            renders = provider.CameraRenderCount - _phaseRenders0;
            renderMs = provider.CameraRenderMilliseconds - _phaseRenderMs0;
        }
        _phases[_phaseNames[_phase]] = new Dictionary<string, object?>
        {
            ["container"] = _container ? _containerId : null,
            ["containerShowGui"] = _container && _containerId.Length > 0 && ExternalModules.Provider is Periapsis.ModHost.Native.NativeModuleProvider shown ? shown.KisFlightShowGui(_containerId) : null,
            ["cameraRenders"] = renders,
            ["cameraRenderMs"] = Math.Round(renderMs, 1),
            ["registry"] = ExternalModules.Provider is Periapsis.ModHost.Native.NativeModuleProvider reg ? reg.RegistryCounts : null,
            ["objectNames"] = ExternalModules.Provider is Periapsis.ModHost.Native.NativeModuleProvider names ? names.ObjectNameCounts : null,
            ["leftover"] = ExternalModules.Provider is Periapsis.ModHost.Native.NativeModuleProvider leftover ? leftover.LeftoverDetail : null,
            ["frames"] = walls.Count,
            ["wallMeanMs"] = Math.Round(walls.Count > 0 ? walls.Average() : double.NaN, 3),
            ["wallP50Ms"] = Math.Round(Percentile(walls, 0.5), 3),
            ["wallP99Ms"] = Math.Round(Percentile(walls, 0.99), 3),
            ["wallMaxMs"] = Math.Round(walls.Count > 0 ? walls.Max() : double.NaN, 3),
            ["framesOver50Ms"] = walls.Count(w => w > 50),
            ["profileMsPerFrame"] = PerfLog.Profiling ? PerfLog.ProfileReport() : null,
        };
    }

    private void Sample()
    {
        var s = Session!;
        var now = (long)Time.GetTicksUsec();
        var wall = (now - _lastUsec) / 1000.0;
        _lastUsec = now;
        _frames++;
        _wallMs.Add(wall);
        if (PerfLog.Profiling)
            PerfLog.ProfileFrame();
        var raw = $"t={_stageSeconds:F2}s wall={wall:F1}ms hz={s.PhysicsRateHz:F0} reasons={s.PhysicsRateReasons} stretched={s.PhysicsTicksStretched} slowed={s.PhysicsTimeSlowed} ticks={s.PhysicsTicksTotal}";
        if (s.PhysicsTimeSlowed)
        {
            _redCount++;
            if (_redFrames.Count < 80)
                _redFrames.Add(raw);
        }
        if (s.PhysicsTicksStretched)
            _stretchCount++;
        if (Math.Abs(s.PhysicsRateHz - _lastRate) > 1e-9)
        {
            _rateChanges++;
            GD.Print($"[Periapsis.Godot] loaded-idle: rate {_lastRate:F0} -> {s.PhysicsRateHz:F0} at {_stageSeconds:F2}s reasons={s.PhysicsRateReasons}");
            _lastRate = s.PhysicsRateHz;
        }
    }

    private static double Percentile(List<double> values, double p)
    {
        if (values.Count == 0)
            return double.NaN;
        var sorted = values.OrderBy(v => v).ToList();
        return sorted[Math.Min(sorted.Count - 1, (int)(p * sorted.Count))];
    }

    private void Finish()
    {
        if (_done)
            return;
        _done = true;
        var s = Session;
        _report["failures"] = _failures.ToArray();
        _report["vessels"] = s?.World.Vessels.Select(v => v.Kind + ":" + v.Pid).ToArray();
        if (ExternalModules.Provider is Periapsis.ModHost.Native.NativeModuleProvider provider)
        {
            _report["cameraProbe"] = provider.CameraProbe;
            _report["cameraRenders"] = provider.CameraRenderCount;
            _report["cameraRenderMs"] = Math.Round(provider.CameraRenderMilliseconds, 1);
            _report["cameraSkips"] = provider.CameraRenderSkips;
        }
        _report["phases"] = _cycle ? _phases : null;
        _report["frames"] = _frames;
        _report["idleSeconds"] = _idleSeconds;
        _report["wallMeanMs"] = Math.Round(_wallMs.Count > 0 ? _wallMs.Average() : double.NaN, 3);
        _report["wallP50Ms"] = Math.Round(Percentile(_wallMs, 0.5), 3);
        _report["wallP99Ms"] = Math.Round(Percentile(_wallMs, 0.99), 3);
        _report["wallMaxMs"] = Math.Round(_wallMs.Count > 0 ? _wallMs.Max() : double.NaN, 3);
        _report["framesOver50Ms"] = _wallMs.Count(w => w > 50);
        _report["framesOver100Ms"] = _wallMs.Count(w => w > 100);
        _report["slowedFrames"] = _redCount;
        _report["stretchedFrames"] = _stretchCount;
        _report["slowedFrameLines"] = _redFrames.ToArray();
        _report["rateChanges"] = _rateChanges;
        _report["rateTransitions"] = s?.PhysicsRateTransitions.Select(t => $"ut={t.UniversalTime:F2} hz={t.Hz} reasons={t.Reasons}").ToArray();
        _report["finalRateHz"] = s?.PhysicsRateHz;
        _report["gc0"] = GC.CollectionCount(0) - _gc0;
        _report["gc1"] = GC.CollectionCount(1) - _gc1;
        _report["gc2"] = GC.CollectionCount(2) - _gc2;
        _report["workingSetMiB"] = System.Environment.WorkingSet / 1048576;
        _report["profileHitches"] = PerfLog.Profiling ? PerfLog.ProfileHitches() : null;
        _report["profileMsPerFrame"] = PerfLog.Profiling ? PerfLog.ProfileReport() : null;
        _report["profileTotalMs"] = PerfLog.Profiling ? PerfLog.ProfileReportCumulative() : null;
        File.WriteAllText(Path.Combine(_outDir, "loaded-idle.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] loaded-idle {(_failures.Count == 0 ? "done" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
