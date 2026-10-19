// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>fuel-flow</c> scenario (plan 365): an asparagus craft (<c>-craft Ships/VAB/Kerbal X.craft</c>, six fuel lines) launched on the pad at full throttle, staged
/// at 1 s as the player does, and staged again by the scenario whenever the tanks the next stage separates are empty (the player's cue). Every sim second the
/// liquid fuel in each group of tanks (grouped by the stage at which their part is separated, the flow priority) is recorded into the report.
/// <para>
/// Held: the group that is separated first empties first, and the groups that are separated later stay full while an earlier group still holds fuel (the core's
/// tanks, never separated, are the last to be touched). The first held rule needs every group to empty in the order of its separation stage.
/// </para>
/// </summary>
public sealed class FuelFlowCheck
{
    public const string Scenario = "fuel-flow";
    public const double ScenarioSeconds = 150.0;
    public const double FirstStageAtSeconds = 1.0;
    private const double SampleEverySeconds = 1.0;

    /// <summary>A group is empty below this many units; "full" is within this share of its starting content.</summary>
    private const double EmptyUnits = 0.5;
    private const double FullShare = 0.999;

    public static bool IsScenario(string? scenario) => string.Equals(scenario, Scenario, StringComparison.OrdinalIgnoreCase);

    private readonly DemoFreePlaySession _session;
    private readonly Action _finish;
    private readonly List<Dictionary<string, object?>> _samples = new();
    private readonly Dictionary<int, double> _start = new();
    private readonly Dictionary<int, double> _emptyAt = new();
    private readonly List<string> _problems = new();
    private readonly List<object> _stagings = new();
    private bool _first = true;
    private double _nextSampleAt;
    private bool _stageNow;
    private bool _firstStaged;
    private int _lastStagedCurrent = int.MaxValue;
    private bool _done;

    /// <summary>True when a held rule failed (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    public FuelFlowCheck(DemoFreePlaySession session, Action finish)
    {
        _session = session;
        _finish = finish;
    }

    public void DriveBeforeStep(double t)
    {
        var request = false;
        if (!_firstStaged && t >= FirstStageAtSeconds)
        {
            _firstStaged = true;
            request = true;
        }
        else if (_stageNow)
        {
            _stageNow = false;
            request = true;
        }
        var held = _session.CurrentControls;
        _session.SetControls(new Periapsis.Sim.Physics.FlightControls(1.0, held.Attitude, StageRequested: request));
    }

    private static Dictionary<int, (double Amount, double Max)> Groups(IReadOnlyList<DemoFreePlaySession.TankLevel> tanks)
    {
        var groups = new Dictionary<int, (double Amount, double Max)>();
        foreach (var t in tanks)
        {
            if (!string.Equals(t.Resource, "LiquidFuel", StringComparison.Ordinal))
                continue;
            groups.TryGetValue(t.DropStage, out var g);
            groups[t.DropStage] = (g.Amount + t.Amount, g.Max + t.MaxAmount);
        }
        return groups;
    }

    public void Sample(double t)
    {
        if (_done)
            return;
        var tanks = _session.DescribeTankLevels();
        if (tanks.Count == 0)
            return;
        var groups = Groups(tanks);
        if (_first)
        {
            _first = false;
            foreach (var (stage, g) in groups)
                _start[stage] = g.Amount;
        }

        // The scenario plays the player: stage when every tank the next stage separates is empty.
        var current = _session.PrimaryInventory?.CurrentStage ?? 0;
        if (_firstStaged && current < _lastStagedCurrent && groups.TryGetValue(current, out var next) && next.Amount < EmptyUnits && next.Max > 0
            && _session.PrimaryInventory?.CurrentStage == current)
        {
            _stageNow = true;
            _lastStagedCurrent = current;
            _stagings.Add(new Dictionary<string, object?> { ["atSeconds"] = Math.Round(t, 2), ["stage"] = current });
        }

        foreach (var (stage, g) in groups)
            if (!_emptyAt.ContainsKey(stage) && g.Amount < EmptyUnits && _start.TryGetValue(stage, out var s0) && s0 > EmptyUnits)
                _emptyAt[stage] = t;

        if (t + 1e-9 < _nextSampleAt)
            return;
        _nextSampleAt = t + SampleEverySeconds;
        var row = new Dictionary<string, object?> { ["t"] = Math.Round(t, 2) };
        foreach (var (stage, g) in groups.OrderByDescending(p => p.Key))
            row["lf@drop" + stage.ToString(CultureInfo.InvariantCulture)] = Math.Round(g.Amount, 1);
        _samples.Add(row);

        // A group separated later (a lower stage number) must be untouched while a group separated earlier still holds fuel.
        var ordered = groups.Keys.OrderByDescending(k => k).ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            var higher = groups[ordered[i]];
            if (higher.Amount < EmptyUnits || _start.GetValueOrDefault(ordered[i]) < EmptyUnits)
                continue;
            for (var j = i + 1; j < ordered.Count; j++)
            {
                var lower = groups[ordered[j]];
                var startLower = _start.GetValueOrDefault(ordered[j]);
                if (startLower > EmptyUnits && lower.Amount < startLower * FullShare && _problems.Count < 5)
                    _problems.Add($"t={t:F1}: tanks separated at stage {ordered[j]} are at {lower.Amount:F1} of {startLower:F1} while those of stage {ordered[i]} still hold {higher.Amount:F1}");
            }
        }

        var allEmpty = groups.All(p => p.Value.Amount < EmptyUnits || _start.GetValueOrDefault(p.Key) < EmptyUnits);
        if (allEmpty && t > 5.0)
            End();
    }

    private void End()
    {
        _done = true;
        _finish();
    }

    public object Report()
    {
        // Order of emptying: higher separation stage first; the never-separated group (-1) last.
        var order = _emptyAt.OrderBy(p => p.Value).Select(p => p.Key).ToList();
        var expected = order.OrderByDescending(k => k).ToList();
        var inOrder = order.SequenceEqual(expected);
        var ok = _problems.Count == 0 && inOrder && _emptyAt.Count >= 2;
        Failed |= !ok;
        return new Dictionary<string, object?>
        {
            ["fuelFlow"] = new Dictionary<string, object?>
            {
                ["passed"] = ok,
                ["emptyOrder"] = order,
                ["emptyAtSeconds"] = _emptyAt.ToDictionary(p => p.Key.ToString(CultureInfo.InvariantCulture), p => (object?)Math.Round(p.Value, 2)),
                ["startLfByDropStage"] = _start.ToDictionary(p => p.Key.ToString(CultureInfo.InvariantCulture), p => (object?)Math.Round(p.Value, 1)),
                ["stagings"] = _stagings,
                ["problems"] = _problems,
                ["samples"] = _samples,
            },
        };
    }
}
