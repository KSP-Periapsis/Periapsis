// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>tick-smooth</c> scenario (plan 1485), run with <c>-install</c>, <c>-craft</c>, <c>-harness tick-smooth</c>. It runs the player's own flight loop (real frame times, the physics clock, the
/// blend between ticks) through a launch and records, for each rendered frame, where the home body is in the camera-local frame (the vessel itself sits at the origin, so the world is what moves on
/// screen). Three phases of <see cref="PhaseSeconds"/> of real time at 30, 60 and uncapped frames a second. Per phase it checks that
/// <list type="bullet">
/// <item>the motion drawn is smooth: the speed read from successive frames changes by at most <see cref="MaxStepChange"/> (relative) from one frame to the next at the 95th percentile (without the blend at 144+ fps
/// the drawn speed alternates between zero and twice the true one);</item>
/// <item>the sim clock keeps real time: the universal time that passed is within <see cref="TimeTolerance"/> of the real time that passed.</item>
/// </list>
/// Writes <c>harness-tick-smooth.json</c> and <c>.png</c>.
/// </summary>
public sealed class TickSmoothCheck
{
    public const string Scenario = "tick-smooth";

    /// <summary>Real seconds of each phase.</summary>
    public const double PhaseSeconds = 3.0;

    /// <summary>Largest frame-to-frame relative change of the drawn speed at the 95th percentile.</summary>
    public const double MaxStepChange = 0.05;

    /// <summary>Largest relative difference between the universal time that passed and the real time that passed.</summary>
    public const double TimeTolerance = 0.05;

    private static readonly int[] PhaseFps = { 30, 60, 0 };
    private const long LeadTicks = 50;
    private const int FramesBeforeShot = 3;

    private sealed class Phase
    {
        public readonly List<double> Speeds = new();
        public double RealSeconds;
        public double UtStart = double.NaN;
        public double UtEnd;
        public long TicksStart = -1;
        public long TicksEnd;
        public int Frames;
        public int FramesWithoutTick;
        public double MaxStep;
        public double P95Step;
        public double UtRatio;
        public bool Smooth;
        public bool TimeKept;
    }

    private readonly DemoFreePlaySession _session;
    private readonly string _outDir;
    private readonly Action<string> _saveShot;
    private readonly Action _finish;
    private readonly Action<string> _log;
    private readonly Phase[] _phases = { new(), new(), new() };
    private int _phase = -1;
    private bool _stageSent;
    private bool _throttleSent;
    private Vec3? _previous;
    private int _shotFrames;
    private bool _done;

    /// <summary>True when a phase failed (the process exits non-zero).</summary>
    public bool Failed { get; private set; }

    public bool Done => _done;

    public TickSmoothCheck(DemoFreePlaySession session, string outDir, Action<string> saveShot, Action finish, Action<string> log)
    {
        _session = session;
        _outDir = outDir;
        _saveShot = saveShot;
        _finish = finish;
        _log = log;
    }

    /// <summary>The keys of this frame: full throttle on the first, one stage press on the second, nothing after.</summary>
    public FlightKeyState Keys()
    {
        var keys = new FlightKeyState();
        if (!_throttleSent)
        {
            keys.ThrottleMax = true;
            _throttleSent = true;
        }
        else if (!_stageSent)
        {
            keys.Stage = true;
            _stageSent = true;
        }
        return keys;
    }

    /// <summary>One rendered frame, after the session was stepped and the frame captured.</summary>
    public void Sample(double realDelta, RenderFrameSnapshot frame)
    {
        if (_done)
            return;
        if (_phase < 0)
        {
            // Lead: the craft is held for the site's collision at first; time starts once a second of physics has run (the engine spooled, the craft moving).
            if (_session.PhysicsTicksTotal >= LeadTicks)
                StartPhase(0);
            return;
        }
        var phase = _phases[_phase];
        Vec3? homePosition = null;
        foreach (var body in frame.Bodies)
        {
            if (body.Id == FlightSessionBootstrap.HomeBodyId)
                homePosition = body.CameraLocalPositionExact;
        }
        if (homePosition is null)
            return;
        if (double.IsNaN(phase.UtStart))
        {
            phase.UtStart = _session.UniversalTime;
            phase.TicksStart = _session.PhysicsTicksTotal;
        }
        phase.UtEnd = _session.UniversalTime;
        phase.TicksEnd = _session.PhysicsTicksTotal;
        phase.RealSeconds += realDelta;
        phase.Frames++;
        if (_session.PhysicsTicksLastFrame == 0)
            phase.FramesWithoutTick++;
        var position = homePosition.Value;
        if (_previous is { } previous && realDelta > 1e-6)
            phase.Speeds.Add((position - previous).Magnitude / realDelta);
        _previous = position;
        if (phase.RealSeconds >= PhaseSeconds)
        {
            Evaluate(phase);
            if (_phase + 1 < PhaseFps.Length)
                StartPhase(_phase + 1);
            else
                Finish();
        }
    }

    private void StartPhase(int index)
    {
        _phase = index;
        _previous = null;
        Engine.MaxFps = PhaseFps[index];
    }

    private void Evaluate(Phase phase)
    {
        var changes = new List<double>();
        for (var i = 1; i < phase.Speeds.Count; i++)
        {
            var a = phase.Speeds[i - 1];
            var b = phase.Speeds[i];
            var mean = 0.5 * (a + b);
            if (mean > 1e-6)
                changes.Add(Math.Abs(b - a) / mean);
        }
        changes.Sort();
        phase.MaxStep = changes.Count > 0 ? changes[^1] : double.NaN;
        phase.P95Step = changes.Count > 0 ? changes[(int)Math.Min(changes.Count - 1, Math.Floor(changes.Count * 0.95))] : double.NaN;
        phase.UtRatio = phase.RealSeconds > 0 ? (phase.UtEnd - phase.UtStart) / phase.RealSeconds : double.NaN;
        phase.Smooth = phase.P95Step <= MaxStepChange;
        phase.TimeKept = Math.Abs(phase.UtRatio - 1.0) <= TimeTolerance;
        if (!phase.Smooth || !phase.TimeKept)
            Failed = true;
    }

    private void Finish()
    {
        Engine.MaxFps = 0;
        _done = true;
        var report = new
        {
            scenario = Scenario,
            tickHz = Math.Round(1.0 / _session.PhysicsTickSeconds, 3),
            maxStepChange = MaxStepChange,
            timeTolerance = TimeTolerance,
            passed = !Failed,
            phases = _phases.Select((p, i) => new
            {
                maxFps = PhaseFps[i],
                frames = p.Frames,
                framesWithoutTick = p.FramesWithoutTick,
                ticks = p.TicksEnd - p.TicksStart,
                realSeconds = Math.Round(p.RealSeconds, 4),
                universalSeconds = Math.Round(p.UtEnd - p.UtStart, 4),
                utOverReal = Math.Round(p.UtRatio, 4),
                p95SpeedStep = Math.Round(p.P95Step, 5),
                maxSpeedStep = Math.Round(p.MaxStep, 5),
                smooth = p.Smooth,
                timeKept = p.TimeKept,
            }).ToArray(),
        };
        Directory.CreateDirectory(_outDir);
        var json = HarnessJson.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(_outDir, "harness-tick-smooth.json"), json + "\n");
        _log($"[Periapsis.Godot] tick-smooth: {(Failed ? "FAILED" : "passed")}; " + string.Join("; ", _phases.Select((p, i) =>
            $"{(PhaseFps[i] == 0 ? "uncapped" : PhaseFps[i] + " fps")}: p95 step {p.P95Step:F4}, ut/real {p.UtRatio:F3}, ticks {p.TicksEnd - p.TicksStart}")));
    }

    /// <summary>Takes the shot and quits once finished (a few frames later, so the screenshot sees a drawn frame).</summary>
    public void Tail()
    {
        if (!_done)
            return;
        if (++_shotFrames == FramesBeforeShot)
            _saveShot(Path.Combine(_outDir, "harness-tick-smooth.png"));
        else if (_shotFrames > FramesBeforeShot)
            _finish();
    }
}
