// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>turns</c> scenario (plan 278): the turn directions of the flight keys, read from the drawn nodes of the Godot head and not from the sim. Run with <c>-site orbit</c> (a
/// craft with reaction wheels; the Aeris 4A is the one the report came from). Each key is held through <see cref="FlightInput.Apply(in FlightKeyState, double)"/>, the code a player's
/// keyboard runs, for a few seconds, and the drawn craft's axes at the start of the phase are compared with where the drawn nodes are at its end. The right-handed Godot world makes
/// the craft's right <c>forward x up</c>:
/// <list type="bullet">
/// <item>yaw right (D): the drawn nose moves toward the craft's right;</item>
/// <item>roll right (E): the drawn part farthest out on the craft's right dips below the start horizon;</item>
/// <item>pitch nose-down (W): the drawn nose dips below the start horizon.</item>
/// </list>
/// Translate right is a velocity, which the drawn nodes do not show (the camera follows the craft), so it is held in the sim test only.
/// The nose and up come from the control frame carried to the world by the rendered root; the part from the rendered part holders. The sim's own version of the same tests is
/// <c>TurnDirection278Tests</c>. On the runway the taxi turn is part of the <c>wheels</c> scenario.
/// </summary>
public sealed class TurnCheck
{
    public const string Scenario = "turns";

    /// <summary>Phase starts (scenario seconds): settle, yaw, roll, pitch; each key is held for <see cref="HoldSeconds"/> and then released.</summary>
    private static readonly (string Name, double Start)[] Phases =
    {
        ("yaw", 1.0), ("roll", 6.0), ("pitch", 11.0),
    };

    public const double HoldSeconds = 3.0;
    public const double ScenarioSeconds = 15.0;

    /// <summary>A move smaller than this (metres of the unit nose, or of the wing) is not a turn.</summary>
    public const double Threshold = 0.04;

    public static bool IsScenario(string? scenario) => string.Equals(scenario, Scenario, StringComparison.OrdinalIgnoreCase);

    private readonly DemoFreePlaySession _session;
    private readonly VesselNodes _vessel;
    private readonly FlightInput _input;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;

    private readonly Dictionary<string, Phase> _phases = new();
    private string? _current;

    /// <summary>True when a measurement failed (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    private sealed class Phase
    {
        public Vector3 Nose0, Up0, Right0, Wing0Offset;
        public int WingIndex;
        public Vector3 Nose1, Wing1Offset;
        public bool Ended;
    }

    public TurnCheck(DemoFreePlaySession session, VesselNodes vessel, FlightInput input, Action<string> saveShot, string outDir)
    {
        _session = session;
        _vessel = vessel;
        _input = input;
        _saveShot = saveShot;
        _outDir = outDir;
    }

    /// <summary>The keys of this frame.</summary>
    public void DriveBeforeStep(double t)
    {
        var keys = new FlightKeyState();
        foreach (var (name, start) in Phases)
        {
            if (t < start || t >= start + HoldSeconds)
                continue;
            switch (name)
            {
                case "yaw": keys.YawPositive = true; break;
                case "roll": keys.RollPositive = true; break;
                case "pitch": keys.PitchNoseDown = true; break;
            }
        }
        _input.Apply(keys, Harness.FixedStepSeconds);
    }

    /// <summary>The drawn axes of the craft this frame.</summary>
    private (Vector3 Nose, Vector3 Up, Vector3 Right) DrawnAxes()
    {
        var frame = _session.ControlFrame;
        var nose = (_vessel.Root.GlobalBasis * GodotFrames.Direction(frame.Rotate(Vec3.UnitZ))).Normalized();
        var up = (_vessel.Root.GlobalBasis * GodotFrames.Direction(frame.Rotate(Vec3.UnitY))).Normalized();
        // The Godot world is right-handed, so the craft's right is forward x up.
        return (nose, up, nose.Cross(up).Normalized());
    }

    public void Sample(double t)
    {
        foreach (var (name, start) in Phases)
        {
            if (t >= start - 0.02 && t < start + 0.02 && !_phases.ContainsKey(name))
                Begin(name);
            if (_phases.TryGetValue(name, out var phase) && !phase.Ended && t >= start + HoldSeconds)
                End(name, phase);
        }
    }

    private void Begin(string name)
    {
        var (nose, up, right) = DrawnAxes();
        var phase = new Phase { Nose0 = nose, Up0 = up, Right0 = right };
        // The drawn part farthest out on the craft's right.
        var best = double.NegativeInfinity;
        for (var i = 0; i < _vessel.PartNodes.Count; i++)
        {
            var offset = _vessel.PartNodes[i].GlobalPosition - _vessel.Root.GlobalPosition;
            var side = offset.Dot(right);
            if (side > best)
            {
                best = side;
                phase.WingIndex = i;
                phase.Wing0Offset = offset;
            }
        }
        _phases[name] = phase;
        _current = name;
    }

    private void End(string name, Phase phase)
    {
        phase.Ended = true;
        var (nose, _, _) = DrawnAxes();
        phase.Nose1 = nose;
        phase.Wing1Offset = _vessel.PartNodes[phase.WingIndex].GlobalPosition - _vessel.Root.GlobalPosition;
        if (name == "yaw")
            _saveShot(System.IO.Path.Combine(_outDir, "turns-yaw.png"));
    }

    /// <summary>The scenario's JSON object.</summary>
    public object Report()
    {
        var rows = new List<object>();
        foreach (var (name, _) in Phases)
        {
            if (!_phases.TryGetValue(name, out var p) || !p.Ended)
            {
                Failed = true;
                rows.Add(new { phase = name, error = "the phase did not finish" });
                continue;
            }
            double measured;
            string what;
            switch (name)
            {
                case "yaw":
                    measured = (p.Nose1 - p.Nose0).Dot(p.Right0);
                    what = "the nose moved toward the craft's right";
                    break;
                case "roll":
                    // The part farthest out on the right, its height over the root along the start up axis: it must fall.
                    measured = -(p.Wing1Offset - p.Wing0Offset).Dot(p.Up0);
                    what = "the farthest right part dipped below the start horizon";
                    break;
                default:
                    measured = -(p.Nose1 - p.Nose0).Dot(p.Up0);
                    what = "the nose dipped below the start horizon";
                    break;
            }
            var pass = measured > Threshold;
            Failed |= !pass;
            rows.Add(new { phase = name, what, measured = Math.Round(measured, 4), wingPart = _vessel.PartNodes[p.WingIndex].Name.ToString(), pass });
        }
        return new { phases = rows, current = _current };
    }
}
