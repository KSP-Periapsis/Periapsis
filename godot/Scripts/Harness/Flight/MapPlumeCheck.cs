// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.GodotHead.Map;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>map-plume</c> scenario (plan 1548): an engine flame must not be drawn on the frames after the map closes when the burn was stopped while the map was open (the craft behind the
/// map is posed five times a second, plan 1487). Kerbal X on the pad (<c>-craft</c>), staged at 1 s at full throttle. Four cycles, each: the map opens, 0.2 s later the throttle is cut, 0.07 s
/// after that (two frames, inside the 200 ms between two poses of the craft behind the map) the map closes, 0.63 s later the engines are lit again. Every frame the scenario counts the plume
/// tubes that are shown and the engines the snapshot says run.
/// <para>
/// Held: on every frame after the map closed and before the relight, no plume tube is shown and no engine runs. Also recorded, to show that the cut fell inside the gap between two poses at
/// least once: the frames behind the open map after the cut that still showed a flame.
/// </para>
/// </summary>
public sealed class MapPlumeCheck
{
    public const string Scenario = "map-plume";
    public const double ScenarioSeconds = 11.0;
    private const double StageAtSeconds = 1.0;
    private const double CutAfterOpen = 0.2, CloseAfterOpen = 0.27, RelightAfterOpen = 0.9;
    private static readonly double[] CycleStarts = { 3.0, 5.0, 7.0, 9.0 };

    public static bool IsScenario(string? scenario) => string.Equals(scenario, Scenario, StringComparison.OrdinalIgnoreCase);

    private readonly DemoFreePlaySession _session;
    private readonly VesselNodes _vessel;
    private readonly MapView _map;
    private bool _staged;
    private int _tubesBeforeCut;
    private int _framesBehindMap, _staleFramesBehindMap;
    private int _framesAfterClose, _framesFlameAfterClose, _framesRunningAfterClose, _firstFlameFrameTubes = -1;
    private double _lastFlameAfterClose = -1;
    private readonly List<object> _closeFrames = new();

    /// <summary>True when a flame was drawn after the map closed, or the run never exercised the case (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    public MapPlumeCheck(DemoFreePlaySession session, VesselNodes vessel, MapView map)
    {
        _session = session;
        _vessel = vessel;
        _map = map;
    }

    private static (double Start, double Phase)? CycleAt(double t)
    {
        foreach (var start in CycleStarts)
        {
            if (t >= start - 1e-9 && t < start + RelightAfterOpen - 1e-9)
                return (start, t - start);
        }
        return null;
    }

    public void DriveBeforeStep(double t)
    {
        var stageNow = !_staged && t >= StageAtSeconds;
        if (stageNow)
            _staged = true;
        var cycle = CycleAt(t);
        var cut = cycle is { Phase: >= CutAfterOpen - 1e-9 };
        var throttle = t < StageAtSeconds || cut ? 0.0 : 1.0;
        var held = _session.CurrentControls;
        _session.SetControls(new FlightControls(throttle, held.Attitude, 0.0, 0.0, 0.0, StageRequested: stageNow));
        var mapWanted = cycle is { Phase: < CloseAfterOpen - 1e-9 };
        if (mapWanted != _map.Active)
            _map.SetShown(mapWanted);
    }

    private int ShownTubes() => _vessel.Plumes.Where(p => p is not null).Sum(p => p!.Nozzles.Count(n => n.Visible));

    public void Sample(double t, RenderFrameSnapshot frame)
    {
        if (frame.Vessels.Count == 0 || frame.Vessels[0].Parts is not { } parts)
            return;
        var tubes = ShownTubes();
        var running = parts.Count(p => p.EngineRunning);
        if (CycleAt(t) is not { } cycle)
        {
            if (t >= StageAtSeconds + 0.5)
                _tubesBeforeCut = Math.Max(_tubesBeforeCut, tubes);
            return;
        }
        if (cycle.Phase < CutAfterOpen - 1e-9)
            return;
        if (_map.Active)
        {
            _framesBehindMap++;
            if (tubes > 0)
                _staleFramesBehindMap++;
            return;
        }
        _framesAfterClose++;
        if (running > 0)
            _framesRunningAfterClose++;
        if (tubes > 0)
        {
            _framesFlameAfterClose++;
            if (_firstFlameFrameTubes < 0)
                _firstFlameFrameTubes = tubes;
            _lastFlameAfterClose = Math.Round(cycle.Phase - CloseAfterOpen, 3);
        }
        if (_closeFrames.Count < 16)
            _closeFrames.Add(new { cycleStart = cycle.Start, afterCloseSeconds = Math.Round(cycle.Phase - CloseAfterOpen, 3), tubes, running });
    }

    public object Report()
    {
        Failed = _tubesBeforeCut == 0 || _framesAfterClose == 0 || _framesFlameAfterClose > 0 || _framesRunningAfterClose > 0;
        return new
        {
            tubesShownWhileBurning = _tubesBeforeCut,
            framesBehindOpenMapAfterCut = _framesBehindMap,
            framesBehindOpenMapStillShowingFlame = _staleFramesBehindMap,
            framesAfterClose = _framesAfterClose,
            framesFlameShownAfterClose = _framesFlameAfterClose,
            firstFlameFrameTubes = _firstFlameFrameTubes,
            lastFlameAfterCloseSeconds = _lastFlameAfterClose,
            framesEngineRunningAfterClose = _framesRunningAfterClose,
            firstFramesAfterClose = _closeFrames,
            failed = Failed,
        };
    }
}
