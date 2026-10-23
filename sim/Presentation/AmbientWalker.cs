// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// One thing an ambient figure does where it stands (plan 546): a looping clip (an idle, a read, a wave), or a work sequence of a start clip played once, a middle clip that loops, and an end clip played once.
/// </summary>
public sealed class AmbientActivity
{
    public AmbientActivity(string? start, string loop, string? end, double startSeconds, double endSeconds, bool work)
    {
        Start = start;
        Loop = loop;
        End = end;
        StartSeconds = startSeconds;
        EndSeconds = endSeconds;
        Work = work;
    }

    /// <summary>The clip played once first (null for a plain loop).</summary>
    public string? Start { get; }

    /// <summary>The clip that loops for the dwell.</summary>
    public string Loop { get; }

    /// <summary>The clip played once last (null for a plain loop).</summary>
    public string? End { get; }

    public double StartSeconds { get; }
    public double EndSeconds { get; }

    /// <summary>True for a job (a screwdriver, a hammer, a push); false for an idle, a read or a wave.</summary>
    public bool Work { get; }
}

/// <summary>
/// The clips of one kind of ambient figure sorted by what they are for (plan 546). Which clip is for what is read off the stored names (OBS-2026-10-23 section 2.4); that is the one
/// part of this that is a reading and not a measurement. <b>[H]</b>
/// </summary>
public sealed class AmbientClipSet
{
    /// <summary>Names tried for the walk, in order (the plain walk of the figure; a mechanic carrying a lug drill has its own).</summary>
    private static readonly string[] WalkNames = { "wkC_forward01", "wkC_casual", "wkC_lugDrill_right_forward01" };

    private AmbientClipSet(string? walk, string rest, IReadOnlyList<AmbientActivity> idles, IReadOnlyList<AmbientActivity> jobs)
    {
        Walk = walk;
        Rest = rest;
        Idles = idles;
        Jobs = jobs;
    }

    /// <summary>The walking clip, or null when the kind has none.</summary>
    public string? Walk { get; }

    /// <summary>The clip played while turning on the spot and the first thing a figure does.</summary>
    public string Rest { get; }

    /// <summary>Activities that are only standing about: the idle clips, a read, a wave.</summary>
    public IReadOnlyList<AmbientActivity> Idles { get; }

    /// <summary>Activities that are a job: a start, middle and end clip, or one working clip.</summary>
    public IReadOnlyList<AmbientActivity> Jobs { get; }

    /// <summary>Sorts a kind's clip names. <paramref name="lengthOf"/> is a clip's length in seconds.</summary>
    public static AmbientClipSet From(IReadOnlyList<string> clipNames, Func<string, double> lengthOf)
    {
        string? walk = null;
        foreach (var candidate in WalkNames)
        {
            if (Contains(clipNames, candidate))
            {
                walk = candidate;
                break;
            }
        }
        var idles = new List<AmbientActivity>();
        var jobs = new List<AmbientActivity>();
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in clipNames)
        {
            if (!name.EndsWith("_start", StringComparison.Ordinal))
                continue;
            var stem = name.Substring(0, name.Length - "_start".Length);
            if (Contains(clipNames, stem + "_mid") && Contains(clipNames, stem + "_end"))
            {
                jobs.Add(new AmbientActivity(name, stem + "_mid", stem + "_end", lengthOf(name), lengthOf(stem + "_end"), true));
                used.Add(name);
                used.Add(stem + "_mid");
                used.Add(stem + "_end");
            }
        }
        foreach (var name in clipNames)
        {
            if (used.Contains(name) || name.StartsWith("wkC_", StringComparison.Ordinal))
                continue;
            // A clip named for an idle, or for reading or notes or a gesture, is standing about; any other clip left (a drill held to the wall) is a job.
            var idle = name.StartsWith("idle", StringComparison.Ordinal) || name.StartsWith("anim", StringComparison.Ordinal)
                || name.StartsWith("notes", StringComparison.Ordinal) || name.StartsWith("reading", StringComparison.Ordinal);
            (idle ? idles : jobs).Add(new AmbientActivity(null, name, null, 0.0, 0.0, !idle));
        }
        var rest = Contains(clipNames, "idle") ? "idle" : idles.Count > 0 ? idles[0].Loop : jobs.Count > 0 ? jobs[0].Loop : walk ?? "";
        return new AmbientClipSet(walk, rest, idles, jobs);
    }

    private static bool Contains(IReadOnlyList<string> names, string name)
    {
        for (var i = 0; i < names.Count; i++)
        {
            if (string.Equals(names[i], name, StringComparison.Ordinal))
                return true;
        }
        return false;
    }
}

/// <summary>What an ambient figure should be playing (plan 546).</summary>
public readonly struct AmbientClipRequest
{
    public AmbientClipRequest(string clip, bool loop, double fadeSeconds, int version)
    {
        Clip = clip;
        Loop = loop;
        FadeSeconds = fadeSeconds;
        Version = version;
    }

    public string Clip { get; }
    public bool Loop { get; }
    public double FadeSeconds { get; }

    /// <summary>Counts up each time the request changes (the head applies a request when it sees a new one).</summary>
    public int Version { get; }
}

/// <summary>
/// What one ambient figure does with its time (plan 546): a deterministic wander over the waypoints its script lists. <b>[H]</b> The install's data holds the figures, the waypoints and
/// the clips but not the behaviour (OBS-2026-10-23 section 3.3); this is Periapsis's own, and every number below is a choice.
/// <list type="bullet">
/// <item>The figure first stands where the scene puts it (a job or an idle, for a time that differs per figure), which it takes to be the listed waypoint nearest to it, then goes to the next
/// one of the list, and on through the list in order, round and round: the order is read as a route. A figure whose list is empty never leaves its place and goes from one activity to the next.</item>
/// <item>At a waypoint it does one activity: a job (half the time, when the kind has one) or an idle. A job is the start clip once, the middle clip looping for 6 to 14 s, the end clip once; an idle
/// loops for 3 to 8 s.</item>
/// <item>It turns on the spot to face the next waypoint (the rest clip, 2.5 rad/s), then walks the straight line at the script's first value, read as a speed in m/s (0.7 on every mechanic and scientist).
/// A waypoint's own height is ignored: the figure keeps its own.</item>
/// </list>
/// The figure's positions are integrated whatever is on screen, so a figure seen again is where it would have walked to; only its pose is skipped out of sight.
/// </summary>
public sealed class AmbientWalker
{
    private enum Phase { Dwell, Turn, Walk }

    private enum Step { Start, Loop, End }

    /// <summary>Seconds of the crossfade between clips.</summary>
    public const double FadeSeconds = 0.25;

    /// <summary>How fast a figure turns on the spot, radians a second.</summary>
    public const double TurnRate = 2.5;

    private readonly AmbientClipSet _clips;
    private readonly IReadOnlyList<(double X, double Z)> _route;
    private readonly double _speed;
    private uint _state;
    private Phase _phase = Phase.Dwell;
    private Step _step;
    private AmbientActivity? _activity;
    private double _timer;
    private int _target;
    private string _clip;
    private bool _loop = true;
    private int _version;

    /// <param name="seed">Any integer: the figure's own, so two figures of one kind do not move in step.</param>
    /// <param name="x">Start position, Unity numbering, in the crew root's frame.</param>
    /// <param name="z">Start position.</param>
    /// <param name="yaw">Start heading, radians.</param>
    /// <param name="speed">Walking speed, m/s (the script's first value).</param>
    /// <param name="route">The waypoints, in the script's order.</param>
    /// <param name="clips">The kind's clips.</param>
    public AmbientWalker(int seed, double x, double z, double yaw, double speed, IReadOnlyList<(double X, double Z)> route, AmbientClipSet clips)
    {
        X = x;
        Z = z;
        Yaw = yaw;
        _speed = System.Math.Max(0.1, speed);
        _route = route;
        _clips = clips;
        _state = unchecked((uint)seed * 2654435761u + 0x9E3779B9u);
        if (_state == 0)
            _state = 1;
        _clip = clips.Rest;
        var nearest = 0;
        var best = double.MaxValue;
        for (var i = 0; i < route.Count; i++)
        {
            var d = (route[i].X - x) * (route[i].X - x) + (route[i].Z - z) * (route[i].Z - z);
            if (d < best)
            {
                best = d;
                nearest = i;
            }
        }
        _target = nearest;
        BeginDwell();
        // The first dwell is cut short by a random part, so the figures do not all set off together.
        _timer *= 0.2 + 0.8 * NextDouble();
    }

    public double X { get; private set; }
    public double Z { get; private set; }

    /// <summary>Heading about the up axis, radians: forward is (sin yaw, cos yaw) in the ground plane.</summary>
    public double Yaw { get; private set; }

    /// <summary>True while the figure is walking between waypoints.</summary>
    public bool Walking => _phase == Phase.Walk;

    /// <summary>True while the figure turns on the spot.</summary>
    public bool Turning => _phase == Phase.Turn;

    /// <summary>The index in the route of the waypoint it is heading for, or last visited.</summary>
    public int Target => _target;

    /// <summary>The clip it should be playing now.</summary>
    public AmbientClipRequest Request => new(_clip, _loop, FadeSeconds, _version);

    private double NextDouble()
    {
        // xorshift32
        var s = _state;
        s ^= s << 13;
        s ^= s >> 17;
        s ^= s << 5;
        _state = s;
        return (s & 0xFFFFFF) / (double)0x1000000;
    }

    private void SetClip(string clip, bool loop)
    {
        if (clip == _clip && loop == _loop)
            return;
        _clip = clip;
        _loop = loop;
        _version++;
    }

    private void BeginDwell()
    {
        _phase = Phase.Dwell;
        var jobs = _clips.Jobs;
        var idles = _clips.Idles;
        var pickJob = jobs.Count > 0 && (idles.Count == 0 || NextDouble() < 0.5);
        var list = pickJob ? jobs : idles;
        if (list.Count == 0)
        {
            _activity = null;
            _step = Step.Loop;
            _timer = 3.0 + 5.0 * NextDouble();
            SetClip(_clips.Rest, true);
            return;
        }
        _activity = list[(int)(NextDouble() * list.Count) % list.Count];
        var seconds = _activity.Work ? 6.0 + 8.0 * NextDouble() : 3.0 + 5.0 * NextDouble();
        if (_activity.Start is { } start)
        {
            _step = Step.Start;
            _timer = _activity.StartSeconds;
            _dwell = seconds;
            SetClip(start, false);
        }
        else
        {
            _step = Step.Loop;
            _timer = seconds;
            SetClip(_activity.Loop, true);
        }
    }

    private double _dwell;

    /// <summary>Moves the figure on by <paramref name="dt"/> seconds.</summary>
    public void Update(double dt)
    {
        if (dt <= 0.0)
            return;
        switch (_phase)
        {
            case Phase.Dwell:
                UpdateDwell(dt);
                break;
            case Phase.Turn:
                UpdateTurn(dt);
                break;
            default:
                UpdateWalk(dt);
                break;
        }
    }

    private void UpdateDwell(double dt)
    {
        _timer -= dt;
        if (_timer > 0.0)
            return;
        if (_activity is { } act && _step == Step.Start)
        {
            _step = Step.Loop;
            _timer = _dwell;
            SetClip(act.Loop, true);
            return;
        }
        if (_activity is { End: { } end } && _step == Step.Loop)
        {
            _step = Step.End;
            _timer = _activity.EndSeconds;
            SetClip(end, false);
            return;
        }
        // The activity is done: on to the next waypoint, or the next thing in place.
        if (_route.Count == 0 || _clips.Walk is null)
        {
            BeginDwell();
            return;
        }
        _target = (_target + 1) % _route.Count;
        if (Distance() < 0.05)
        {
            BeginDwell();
            return;
        }
        _phase = Phase.Turn;
        SetClip(_clips.Rest, true);
    }

    private double Distance()
    {
        var (tx, tz) = _route[_target];
        return System.Math.Sqrt((tx - X) * (tx - X) + (tz - Z) * (tz - Z));
    }

    private double Heading()
    {
        var (tx, tz) = _route[_target];
        return System.Math.Atan2(tx - X, tz - Z);
    }

    private static double Wrap(double angle)
    {
        while (angle > System.Math.PI)
            angle -= 2.0 * System.Math.PI;
        while (angle < -System.Math.PI)
            angle += 2.0 * System.Math.PI;
        return angle;
    }

    private void UpdateTurn(double dt)
    {
        var diff = Wrap(Heading() - Yaw);
        var step = TurnRate * dt;
        if (System.Math.Abs(diff) <= step)
        {
            Yaw = Heading();
            _phase = Phase.Walk;
            SetClip(_clips.Walk!, true);
            return;
        }
        Yaw += diff > 0 ? step : -step;
    }

    private void UpdateWalk(double dt)
    {
        var (tx, tz) = _route[_target];
        var dx = tx - X;
        var dz = tz - Z;
        var distance = System.Math.Sqrt(dx * dx + dz * dz);
        var step = _speed * dt;
        if (distance <= step)
        {
            X = tx;
            Z = tz;
            BeginDwell();
            return;
        }
        X += dx / distance * step;
        Z += dz / distance * step;
    }
}
