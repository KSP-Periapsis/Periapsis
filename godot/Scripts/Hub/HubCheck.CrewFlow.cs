// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Globalization;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 367: the owner's flow as a script, through the real boot flow (start menu, new game, hub, a click on the runway, the craft picker's Stock tab, Aeris 4A): press Crew
/// <c>a</c> seconds after the launch, close it, press it again at <c>b</c> seconds, and press the first person's EVA button at <c>c</c> seconds. <c>PERIAPSIS_CREWFLOW="a,b,c"</c> turns it on
/// (for example <c>1.5,30,35</c>); run it with <c>-perf-log</c> and read the stalls from the log.
/// </summary>
public sealed partial class HubCheck
{
    private int _crewPhase;
    private double _crewSeconds;

    private static double[]? CrewFlowTimes
    {
        get
        {
            var text = System.Environment.GetEnvironmentVariable("PERIAPSIS_CREWFLOW");
            if (string.IsNullOrWhiteSpace(text))
                return null;
            var parts = text.Split(',');
            if (parts.Length != 3 || parts.Any(p => !double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out _)))
                return null;
            return parts.Select(p => double.Parse(p, CultureInfo.InvariantCulture)).ToArray();
        }
    }

    private static bool CrewFlowOn => CrewFlowTimes is not null;

    private void CrewFlowTick(Boot flight)
    {
        var t = CrewFlowTimes!;
        var hud = flight.FlightHud!;
        _crewSeconds = _stepSeconds;
        switch (_crewPhase)
        {
            case 0 when _crewSeconds >= t[0]:
                PerfLog.Event("script: press Crew (first)");
                hud.Rail!.ButtonFor(ToolRail.CrewId)?.EmitSignal(BaseButton.SignalName.Pressed);
                _crewPhase = 1;
                break;
            case 1 when _crewSeconds >= t[0] + 3.0:
                PerfLog.Event("script: press Crew (close)");
                hud.Rail!.ButtonFor(ToolRail.CrewId)?.EmitSignal(BaseButton.SignalName.Pressed);
                _crewPhase = 2;
                break;
            case 2 when _crewSeconds >= t[1]:
                PerfLog.Event("script: press Crew (again)");
                hud.Rail!.ButtonFor(ToolRail.CrewId)?.EmitSignal(BaseButton.SignalName.Pressed);
                _crewPhase = 3;
                break;
            case 3 when _crewSeconds >= t[2]:
                var panel = hud.Crew!;
                _report["crewAboard"] = string.Join(",", panel.RowNames);
                if (panel.RowNames.Count > 0)
                {
                    PerfLog.Event("script: press EVA");
                    panel.EvaButtonFor(panel.RowNames[0])?.EmitSignal(BaseButton.SignalName.Pressed);
                }
                _crewPhase = 4;
                _crewEvaAt = _crewSeconds;
                break;
            case 4 when _crewSeconds >= _crewEvaAt + 5.0:
                _report["perfStalls"] = PerfLog.Stalls;
                _report["perfWorstMs"] = Math.Round(PerfLog.WorstMilliseconds, 1);
                Finish();
                break;
        }
    }

    private double _crewEvaAt;
}
