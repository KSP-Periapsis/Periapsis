// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Robotics;

namespace Periapsis.Sim.Robotics;

/// <summary>
/// The numbers of the KAL controller (plan 459, robotics step 7). The saved form is read from the install's own crafts (5 of the 220 hold a <c>ModuleRoboticController</c>, 8 modules, <c>[C]</c> where marked): a module keeps
/// <c>sequencePosition</c>, <c>sequencePlaySpeed</c> (a percent), <c>sequenceLength</c> (5 in all 8), <c>sequenceIsPlaying</c>, <c>sequenceDirection</c>, <c>sequenceLoopMode</c> and a <c>CONTROLLEDAXES</c> node of <c>AXIS</c> nodes, each naming a
/// part by <c>persistentId</c>, a field by <c>axisName</c> and holding a <c>timeValueCurve</c> of <c>key = time value inTangent outTangent</c>. What the controller <i>does</i> with them is <c>[H]</c> until an owner walkthrough
/// of the shipped window (roadmap section 7); every such rule is a number or a rule in this file or in <see cref="KalPlayback"/>.
/// </summary>
public static class KalConstants
{
    /// <summary><c>[H]</c> The most tracks one KAL holds (a track drives one field of one part).</summary>
    public const int MaxTracks = 64;

    /// <summary><c>[H]</c> The most key frames one track holds.</summary>
    public const int MaxKeysPerTrack = 1000;

    /// <summary><c>[C]</c> The length a program has until the player sets one: <c>sequenceLength = 5</c> in all 8 saved modules. Seconds <c>[H]</c> (the curve keys are in the same unit).</summary>
    public const double DefaultLength = 5.0;

    /// <summary>The playback speed range, a share of full speed. <c>[C]</c> that full is 100 percent (<c>sequencePlaySpeed = 100</c> in all 8, and the part's own <c>SequencePlaySpeedZeroAction</c> and <c>SequencePlaySpeedFullAction</c> name the two ends); <c>[H]</c> that nothing is faster.</summary>
    public const double MinPlaySpeed = 0.0, MaxPlaySpeed = 1.0;

    /// <summary><c>[H]</c> A KAL with no <c>RESOURCE</c> row in its config draws this much EC per second while it plays (the install's <c>controller1000</c> says 0.1; <c>[P]</c> for "while powered").</summary>
    public const double DefaultEcPerSecond = 0.1;

    /// <summary>The keys' tangent comparison: two slopes within this (absolute plus relative) are the same.</summary>
    public const double TangentTolerance = 1e-9;

    /// <summary><c>[H]</c> A new key frame of a value that is a switch (lock, motor, direction) holds until the next key; every other field interpolates by its tangents (a straight line by default).</summary>
    public static KalTangents DefaultTangents(KalField field) => field is KalField.Locked or KalField.Motor or KalField.Inverted ? KalTangents.Step : KalTangents.Auto;
}

/// <summary>A field of a servo, rotor or blade that a KAL track drives: the player-facing settings of plan 432 (step 3's rows), written as commands, never as poses.</summary>
public enum KalField
{
    /// <summary>A servo's target angle or extension (<c>targetAngle</c>, <c>targetExtension</c> <c>[H]</c> names); a rotor's rpm target (<c>rpmLimit</c> <c>[C]</c>).</summary>
    Target,

    /// <summary>A servo's traverse speed (<c>traverseVelocity</c> <c>[H]</c>); a rotor has none.</summary>
    Speed,

    /// <summary>A rotor's torque share, in percent (<c>servoMotorLimit</c> <c>[C]</c>).</summary>
    TorqueLimit,

    /// <summary>A blade's deploy angle in degrees (<c>deployAngle</c> <c>[C]</c>, the field the install's stock programs drive 16 times). <c>[H]</c> that it sets the pitch of the rotor that carries the blade, as a share of the blade's control range.</summary>
    DeployAngle,

    /// <summary>The lock (a rotor: the brake), a switch: 0.5 and over is on (<c>servoIsLocked</c>). <c>[H]</c>: ours; the original's switches are controlled actions, whose saved form no stock craft shows.</summary>
    Locked,

    /// <summary>The motor, a switch (<c>servoMotorIsEngaged</c>). <c>[H]</c>.</summary>
    Motor,

    /// <summary>The direction, a switch: 0.5 and over is reversed (<c>servoIsInverted</c>). <c>[H]</c>.</summary>
    Inverted,
}

/// <summary>How a key's two tangents are kept. The file holds only the numbers; the mode says how an edit moves them.</summary>
public enum KalTangents
{
    /// <summary>Straight lines to the neighbours: the in tangent is the slope from the previous key, the out tangent the slope to the next (0 at the ends); recomputed when the keys change.</summary>
    Auto,

    /// <summary>Both tangents 0: the curve eases in and out of the key.</summary>
    Flat,

    /// <summary>The value holds after this key until the next one: the out tangent is infinite (the way a curve says "constant"); the in tangent is the straight line from the previous key, so the segment arriving at the key is not changed.</summary>
    Step,

    /// <summary>The tangents are the numbers as given (the original's curves have such keys: 3 of the 24 stock axes).</summary>
    Free,
}

/// <summary>How the play head ends a run.</summary>
public enum KalMode
{
    /// <summary>It stops at the end (<c>sequenceLoopMode = Once</c> <c>[C]</c>).</summary>
    Once,

    /// <summary>It starts again (the part's <c>SequenceLoopRepeatAction</c> <c>[C]</c>; the saved name <c>Repeat</c> is <c>[H]</c>).</summary>
    Loop,

    /// <summary>It turns round and runs back (<c>SequenceLoopPingPongAction</c> <c>[C]</c>; the saved name <c>PingPong</c> <c>[H]</c>).</summary>
    PingPong,
}

/// <summary>Whether the play head runs.</summary>
public enum KalRun
{
    Stopped,
    Playing,
    Paused,
}

/// <summary>
/// One key frame of a track, as the original's curve key: the time (seconds from the program's start), the value and the two tangents (slopes, value per second). <see cref="Mode"/> says how an edit moves the tangents; the
/// file holds the four numbers only.
/// </summary>
public readonly record struct KalKey(double Time, double Value, double InTangent = 0.0, double OutTangent = 0.0, KalTangents Mode = KalTangents.Auto)
{
    /// <summary>The key's value holds until the next key.</summary>
    public bool IsStep => double.IsPositiveInfinity(OutTangent) || double.IsPositiveInfinity(InTangent);
}

/// <summary>
/// One track of a program: a field of one part and its key frames in time order. Immutable; the keys are sorted (stably), capped at <see cref="KalConstants.MaxKeysPerTrack"/> and their tangents settled when it is made.
/// The part is named by its id in the vessel (the craft's part value in a launched craft, the draft's entry id in the editor); a craft file names it by <c>persistentId</c>, translated at the boundary, and a track whose part
/// is gone is dropped with a warning.
/// </summary>
public sealed class KalTrack : IEquatable<KalTrack>
{
    public KalTrack(string partId, KalField field, IEnumerable<KalKey> keys)
    {
        Guard.ThrowIfNull(partId);
        Guard.ThrowIfNull(keys);
        PartId = partId;
        Field = field;
        var sorted = keys.Where(k => !double.IsNaN(k.Time) && !double.IsInfinity(k.Time) && !double.IsNaN(k.Value) && !double.IsInfinity(k.Value)
                && !double.IsNaN(k.InTangent) && !double.IsNaN(k.OutTangent))
            .Select((k, i) => (k, i)).OrderBy(p => p.k.Time).ThenBy(p => p.i).Select(p => p.k).Take(KalConstants.MaxKeysPerTrack).ToArray();
        Keys = Settle(sorted);
    }

    public string PartId { get; }

    public KalField Field { get; }

    public IReadOnlyList<KalKey> Keys { get; }

    /// <summary>The time of the last key, 0 with none.</summary>
    public double EndTime => Keys.Count == 0 ? 0.0 : Keys[Keys.Count - 1].Time;

    public KalTrack WithKeys(IEnumerable<KalKey> keys) => new(PartId, Field, keys);

    public KalTrack WithPart(string partId) => new(partId, Field, Keys);

    /// <summary>The slope between two keys, 0 when they share a time.</summary>
    public static double Slope(KalKey a, KalKey b) => b.Time - a.Time <= 1e-12 ? 0.0 : (b.Value - a.Value) / (b.Time - a.Time);

    /// <summary>The keys with the tangents of every <see cref="KalTangents.Auto"/>, <see cref="KalTangents.Flat"/> and <see cref="KalTangents.Step"/> key settled from their neighbours; <see cref="KalTangents.Free"/> keys keep their numbers.</summary>
    public static KalKey[] Settle(KalKey[] keys)
    {
        var settled = new KalKey[keys.Length];
        for (var i = 0; i < keys.Length; i++)
        {
            var k = keys[i];
            settled[i] = k.Mode switch
            {
                KalTangents.Auto => k with { InTangent = i > 0 ? Slope(keys[i - 1], k) : 0.0, OutTangent = i < keys.Length - 1 ? Slope(k, keys[i + 1]) : 0.0 },
                KalTangents.Flat => k with { InTangent = 0.0, OutTangent = 0.0 },
                KalTangents.Step => k with { InTangent = i > 0 ? Slope(keys[i - 1], k) : 0.0, OutTangent = double.PositiveInfinity },
                _ => k,
            };
        }
        return settled;
    }

    /// <summary>The mode a saved key is in: its tangents read as straight lines, as flat, as a step, or as given.</summary>
    public static KalTangents Classify(KalKey[] keys, int i)
    {
        var k = keys[i];
        if (double.IsPositiveInfinity(k.OutTangent))
            return KalTangents.Step;
        var inSlope = i > 0 ? Slope(keys[i - 1], k) : 0.0;
        var outSlope = i < keys.Length - 1 ? Slope(k, keys[i + 1]) : 0.0;
        if (Same(k.InTangent, inSlope) && Same(k.OutTangent, outSlope))
            return KalTangents.Auto;
        return Same(k.InTangent, 0.0) && Same(k.OutTangent, 0.0) ? KalTangents.Flat : KalTangents.Free;
    }

    private static bool Same(double a, double b) => System.Math.Abs(a - b) <= KalConstants.TangentTolerance * (1.0 + System.Math.Max(System.Math.Abs(a), System.Math.Abs(b)));

    public bool Equals(KalTrack? other)
    {
        if (other is null || !string.Equals(PartId, other.PartId, StringComparison.Ordinal) || Field != other.Field || Keys.Count != other.Keys.Count)
            return false;
        for (var i = 0; i < Keys.Count; i++)
        {
            if (Keys[i] != other.Keys[i])
                return false;
        }
        return true;
    }

    public override bool Equals(object? obj) => Equals(obj as KalTrack);

    public override int GetHashCode() => HashCode.Combine(PartId, Field, Keys.Count);
}

/// <summary>A KAL's program: its tracks, the loop mode, the play speed (a share of full) and the length. Immutable and value-equal.</summary>
public sealed class KalProgram : IEquatable<KalProgram>
{
    public static readonly KalProgram Empty = new(Array.Empty<KalTrack>());

    public KalProgram(IEnumerable<KalTrack> tracks, KalMode mode = KalMode.Once, double speed = 1.0, double? length = null, string? extra = null)
    {
        Guard.ThrowIfNull(tracks);
        Tracks = tracks.Take(KalConstants.MaxTracks).ToArray();
        Mode = mode;
        Speed = double.IsNaN(speed) || double.IsInfinity(speed) ? 1.0 : System.Math.Clamp(speed, KalConstants.MinPlaySpeed, KalConstants.MaxPlaySpeed);
        Length = length is { } l && !double.IsNaN(l) && !double.IsInfinity(l) && l > 0 ? l : KalConstants.DefaultLength;
        Extra = string.IsNullOrEmpty(extra) ? null : extra;
    }

    public IReadOnlyList<KalTrack> Tracks { get; }

    public KalMode Mode { get; }

    /// <summary>The play speed as a share of full (1 plays in real time, 0 holds the play head).</summary>
    public double Speed { get; }

    /// <summary>How long the program runs, seconds (the play head runs the whole length; keys past it are never reached).</summary>
    public double Length { get; }

    /// <summary>The module's fields and nodes this build does not understand (window place, axis groups, controlled actions), as config text, written back as read.</summary>
    public string? Extra { get; }

    /// <summary>How long the program runs.</summary>
    public double Duration => Length;

    /// <summary>True when there is nothing to save: no track, the default mode, speed and length, nothing kept.</summary>
    public bool IsDefault => Tracks.Count == 0 && Mode == KalMode.Once && System.Math.Abs(Speed - 1.0) < 1e-12 && System.Math.Abs(Length - KalConstants.DefaultLength) < 1e-12 && Extra is null;

    public KalProgram WithTracks(IEnumerable<KalTrack> tracks) => new(tracks, Mode, Speed, Length, Extra);

    public KalProgram WithMode(KalMode mode) => new(Tracks, mode, Speed, Length, Extra);

    public KalProgram WithSpeed(double speed) => new(Tracks, Mode, speed, Length, Extra);

    public KalProgram WithLength(double? length) => new(Tracks, Mode, Speed, length, Extra);

    public KalProgram WithExtra(string? extra) => new(Tracks, Mode, Speed, Length, extra);

    /// <summary>The program with every part id that <paramref name="renamed"/> maps replaced (a dock or a rename).</summary>
    public KalProgram RenameParts(IReadOnlyDictionary<string, string> renamed)
    {
        if (renamed.Count == 0 || !Tracks.Any(t => renamed.ContainsKey(t.PartId)))
            return this;
        return WithTracks(Tracks.Select(t => renamed.TryGetValue(t.PartId, out var n) ? t.WithPart(n) : t));
    }

    /// <summary>The tracks whose part is not among <paramref name="exists"/> (a part that is gone).</summary>
    public IReadOnlyList<KalTrack> Missing(Func<string, bool> exists) => Tracks.Where(t => !exists(t.PartId)).ToArray();

    public bool Equals(KalProgram? other)
    {
        if (other is null || Mode != other.Mode || Tracks.Count != other.Tracks.Count || System.Math.Abs(Speed - other.Speed) > 1e-12
            || System.Math.Abs(Length - other.Length) > 1e-12 || !string.Equals(Extra, other.Extra, StringComparison.Ordinal))
            return false;
        for (var i = 0; i < Tracks.Count; i++)
        {
            if (!Tracks[i].Equals(other.Tracks[i]))
                return false;
        }
        return true;
    }

    public override bool Equals(object? obj) => Equals(obj as KalProgram);

    public override int GetHashCode() => HashCode.Combine(Mode, Tracks.Count, Length);
}

/// <summary>A KAL in flight: the program, where the play head is, whether it runs and which way. Value-equal (the program compares by content).</summary>
/// <param name="Program">The program.</param>
/// <param name="PlayHead">Seconds from the program's start, 0 to <see cref="KalProgram.Duration"/> (<c>sequencePosition</c>).</param>
/// <param name="Run">Stopped, playing or paused (the file holds <c>sequenceIsPlaying</c> only).</param>
/// <param name="Direction">+1 plays forward, -1 backward (<c>sequenceDirection</c>; a ping-pong turns this itself).</param>
/// <param name="WriteDue">The play head was moved by hand (stop, seek, to start, to end): the values at it are written to the fields once even though nothing plays.</param>
public sealed record KalState(KalProgram Program, double PlayHead = 0.0, KalRun Run = KalRun.Stopped, int Direction = 1, bool WriteDue = false);

/// <summary>One value a KAL writes: the part, the field and the value.</summary>
public readonly record struct KalValue(string PartId, KalField Field, double Value);

/// <summary>
/// The playback law of a KAL (plan 459), all pure: the play head advances by <c>dt * speed</c> in the program's mode, and the value of a track at a time is its keys interpolated by their tangents (a cubic Hermite curve, the
/// shape of the original's curve keys). A closed form in the time, so a long warp step and many short ones land in the same place, and a save and resume mid-play is exact.
/// </summary>
public static class KalPlayback
{
    /// <summary>
    /// The value of <paramref name="track"/> at <paramref name="time"/>: before the first key the first value, after the last the last value, between two keys the cubic Hermite curve of their tangents (a step key holds its value
    /// until the next). Null with no key. A binary search, so a thousand keys cost the same as ten.
    /// </summary>
    public static double? Evaluate(KalTrack track, double time)
    {
        Guard.ThrowIfNull(track);
        var keys = track.Keys;
        if (keys.Count == 0)
            return null;
        if (time <= keys[0].Time)
            return keys[0].Value;
        var last = keys[keys.Count - 1];
        if (time >= last.Time)
            return last.Value;
        // The last key whose time is at or before the time.
        int lo = 0, hi = keys.Count - 1;
        while (hi - lo > 1)
        {
            var mid = (lo + hi) >> 1;
            if (keys[mid].Time <= time)
                lo = mid;
            else
                hi = mid;
        }
        var a = keys[lo];
        var b = keys[hi];
        var h = b.Time - a.Time;
        if (h <= 1e-12 || double.IsInfinity(a.OutTangent) || double.IsInfinity(b.InTangent))
            return a.Value;
        var u = (time - a.Time) / h;
        var u2 = u * u;
        var u3 = u2 * u;
        return (2.0 * u3 - 3.0 * u2 + 1.0) * a.Value + (u3 - 2.0 * u2 + u) * h * a.OutTangent + (-2.0 * u3 + 3.0 * u2) * b.Value + (u3 - u2) * h * b.InTangent;
    }

    /// <summary>Every value the program writes with the play head at <paramref name="time"/>, in track order.</summary>
    public static IReadOnlyList<KalValue> ValuesAt(KalProgram program, double time)
    {
        var list = new List<KalValue>(program.Tracks.Count);
        foreach (var track in program.Tracks)
        {
            if (Evaluate(track, time) is { } v)
                list.Add(new KalValue(track.PartId, track.Field, v));
        }
        return list;
    }

    /// <summary>
    /// One step of <paramref name="dt"/> seconds of simulated time. While playing the head moves by <c>dt * speed</c> in the state's direction and the step writes; at the end a "once" program stops there (its last
    /// values written), a loop wraps, a ping-pong turns round. A state that is not playing changes nothing but its <see cref="KalState.WriteDue"/> flag, which the step reports and clears.
    /// </summary>
    public static (KalState State, bool Write) Advance(KalState state, double dt)
    {
        Guard.ThrowIfNull(state);
        if (state.Run != KalRun.Playing || dt <= 0)
            return (state.WriteDue ? state with { WriteDue = false } : state, state.WriteDue);
        var duration = state.Program.Duration;
        var move = dt * state.Program.Speed;
        var head = state.PlayHead;
        var direction = state.Direction >= 0 ? 1 : -1;
        var run = KalRun.Playing;
        switch (state.Program.Mode)
        {
            case KalMode.Once:
                head += direction * move;
                if (head >= duration && direction > 0)
                {
                    head = duration;
                    run = KalRun.Stopped;
                }
                else if (head <= 0.0 && direction < 0)
                {
                    head = 0.0;
                    run = KalRun.Stopped;
                }
                break;
            case KalMode.Loop:
                head = Mod(head + direction * move, duration);
                break;
            default:
            {
                // The unfolded coordinate runs 0 to 2 * duration round the out and back; the head is its fold.
                var p = direction > 0 ? head : 2.0 * duration - head;
                p = Mod(p + move, 2.0 * duration);
                if (p <= duration)
                {
                    head = p;
                    direction = 1;
                }
                else
                {
                    head = 2.0 * duration - p;
                    direction = -1;
                }
                break;
            }
        }
        return (state with { PlayHead = head, Run = run, Direction = direction, WriteDue = false }, true);
    }

    private static double Mod(double x, double period)
    {
        var r = x % period;
        return r < 0 ? r + period : r;
    }

    /// <summary>Play in <paramref name="direction"/> (+1 or -1). A "once" program at its end plays again from the start (backward: from the end).</summary>
    public static KalState Play(KalState state, int direction)
    {
        var d = direction >= 0 ? 1 : -1;
        var duration = state.Program.Duration;
        var head = state.PlayHead;
        if (state.Run != KalRun.Playing && state.Program.Mode == KalMode.Once)
        {
            if (d > 0 && head >= duration - 1e-12)
                head = 0.0;
            else if (d < 0 && head <= 1e-12)
                head = duration;
        }
        return state with { PlayHead = head, Run = KalRun.Playing, Direction = d, WriteDue = false };
    }

    /// <summary>Pause: the head stays where it is.</summary>
    public static KalState Pause(KalState state) => state.Run == KalRun.Playing ? state with { Run = KalRun.Paused } : state;

    /// <summary>Stop: the head goes back to the start and the values there are written once.</summary>
    public static KalState Stop(KalState state) => state with { PlayHead = 0.0, Run = KalRun.Stopped, Direction = 1, WriteDue = true };

    /// <summary>Play when it is not playing, pause when it is (<c>TogglePlayAction</c>).</summary>
    public static KalState Toggle(KalState state) => state.Run == KalRun.Playing ? Pause(state) : Play(state, state.Direction);

    /// <summary>Flip the direction (<c>ToggleDirectionAction</c>); the run state stays.</summary>
    public static KalState ToggleDirection(KalState state) => state with { Direction = state.Direction >= 0 ? -1 : 1 };

    /// <summary>The next loop mode in the cycle once, repeat, ping-pong (<c>ToggleLoopModeAction</c>; the order is <c>[H]</c>).</summary>
    public static KalState ToggleMode(KalState state) =>
        state with { Program = state.Program.WithMode(state.Program.Mode switch { KalMode.Once => KalMode.Loop, KalMode.Loop => KalMode.PingPong, _ => KalMode.Once }) };

    /// <summary>Move the head to <paramref name="time"/> (kept inside the program) and write the values there once.</summary>
    public static KalState Seek(KalState state, double time) =>
        state with { PlayHead = System.Math.Clamp(double.IsNaN(time) ? 0.0 : time, 0.0, state.Program.Duration), WriteDue = true };

    /// <summary>To the start: the head at 0, the run state kept (a playing program goes on from there).</summary>
    public static KalState ToStart(KalState state) => Seek(state, 0.0);

    /// <summary>To the end: the head at the program's length.</summary>
    public static KalState ToEnd(KalState state) => Seek(state, state.Program.Duration);

    /// <summary>
    /// The settings after the KAL wrote <paramref name="value"/> to <paramref name="field"/> of the servo or rotor of <paramref name="spec"/>. A command, not a pose: the servo follows at its own speed limit.
    /// <paramref name="bladeRangeDegrees"/> is the control range of the blade a <see cref="KalField.DeployAngle"/> track names (the rotor's pitch is the deploy angle as a share of it).
    /// </summary>
    public static RoboticSettings Apply(RoboticServoSpec spec, RoboticSettings settings, KalField field, double value, double bladeRangeDegrees = 0.0)
    {
        Guard.ThrowIfNull(spec);
        var on = value >= 0.5;
        return field switch
        {
            KalField.Target => spec.Kind == RoboticKind.Rotor
                ? settings with { Target = System.Math.Clamp(value, 0.0, spec.RpmLimit ?? spec.TraverseMax) }
                : settings with { Target = value },
            KalField.Speed => spec.Kind == RoboticKind.Rotor ? settings : settings with { Speed = System.Math.Clamp(value, spec.TraverseMin, System.Math.Max(spec.TraverseMin, spec.TraverseMax)) },
            KalField.TorqueLimit => spec.Kind == RoboticKind.Rotor ? settings with { TorqueLimit = System.Math.Clamp(value / 100.0, 0.0, 1.0) } : settings,
            KalField.DeployAngle => spec.Kind == RoboticKind.Rotor && bladeRangeDegrees > 1e-9 ? settings with { Pitch = System.Math.Clamp(value / bladeRangeDegrees, -1.0, 1.0) } : settings,
            KalField.Locked => settings with { Locked = on },
            KalField.Motor => settings with { MotorOn = on },
            KalField.Inverted => settings with { Inverted = on },
            _ => settings,
        };
    }
}

/// <summary>A part a KAL track can drive (plan 459): a servo or rotor (its <see cref="Spec"/>) or a rotor's blade (<see cref="BladeRangeDegrees"/>, its control range), with the id it has in the vessel or the draft and the title the window shows.</summary>
public sealed record KalTargetPart(string PartId, string Title, RoboticServoSpec? Spec, double BladeRangeDegrees = 0.0)
{
    /// <summary>A blade: it offers the deploy angle only.</summary>
    public bool IsBlade => Spec is null;

    /// <summary>The fields this part offers a track.</summary>
    public IReadOnlyList<KalField> Fields => Spec is null
        ? new[] { KalField.DeployAngle }
        : Spec.Kind == RoboticKind.Rotor
            ? new[] { KalField.Target, KalField.TorqueLimit, KalField.Locked, KalField.Motor, KalField.Inverted }
            : new[] { KalField.Target, KalField.Speed, KalField.Locked, KalField.Motor, KalField.Inverted };

    /// <summary>The label of a field on this part ("Target angle", "RPM target", "Deploy angle").</summary>
    public string Label(KalField field)
    {
        var rotor = Spec?.Kind == RoboticKind.Rotor;
        return field switch
        {
            KalField.Target => rotor ? "RPM target" : Spec is { IsLinear: true } ? "Target extension" : "Target angle",
            KalField.Speed => "Speed",
            KalField.TorqueLimit => "Torque limit",
            KalField.DeployAngle => "Deploy angle",
            KalField.Locked => rotor ? "Brake" : "Lock",
            KalField.Motor => "Motor",
            _ => "Direction",
        };
    }

    /// <summary>The label of a track on this part: "Hinge: Target angle".</summary>
    public string TrackLabel(KalField field) => Title + ": " + Label(field);

    /// <summary>The unit of a field's value, "" for a switch.</summary>
    public string Unit(KalField field) => field switch
    {
        KalField.Target => Spec?.Kind == RoboticKind.Rotor ? "rpm" : Spec is { IsLinear: true } ? "m" : "deg",
        KalField.Speed => Spec is { IsLinear: true } ? "m/s" : "deg/s",
        KalField.TorqueLimit => "%",
        KalField.DeployAngle => "deg",
        _ => string.Empty,
    };

    /// <summary>The range a value of the field can take on this part (what the window clamps a typed value to).</summary>
    public (double Min, double Max) Range(KalField field)
    {
        if (Spec is null)
            return (-System.Math.Max(BladeRangeDegrees, 1.0), System.Math.Max(BladeRangeDegrees, 1.0));
        return field switch
        {
            KalField.Target => Spec.Kind == RoboticKind.Rotor ? (0.0, Spec.RpmLimit ?? Spec.TraverseMax) : (Spec.HardMin ?? -180.0, Spec.HardMax ?? 180.0),
            KalField.Speed => (Spec.TraverseMin, System.Math.Max(Spec.TraverseMin, Spec.TraverseMax)),
            KalField.TorqueLimit => (0.0, 100.0),
            _ => (0.0, 1.0),
        };
    }

    /// <summary>The text of a value of a field ("37.5 deg", "on").</summary>
    public string ValueText(KalField field, double value)
    {
        if (KalFields.IsSwitch(field))
            return value >= 0.5 ? "on" : "off";
        var unit = Unit(field);
        return value.ToString("0.###", CultureInfo.InvariantCulture) + (unit.Length == 0 ? string.Empty : " " + unit);
    }
}

/// <summary>Rules about the KAL's fields that need no part.</summary>
public static class KalFields
{
    /// <summary>True for a switch (a value of 0 or 1 that holds).</summary>
    public static bool IsSwitch(KalField field) => field is KalField.Locked or KalField.Motor or KalField.Inverted;

    /// <summary>The value a field has now for these settings (what a new track starts at): the target the part would move to, its speed, the torque share in percent, a switch as 0 or 1. A blade's deploy angle is the rotor's pitch times the blade's range.</summary>
    public static double CurrentValue(KalField field, RoboticServoSpec spec, RoboticSettings settings, double bladeRangeDegrees = 0.0)
    {
        Guard.ThrowIfNull(spec);
        Guard.ThrowIfNull(settings);
        return field switch
        {
            KalField.Target => spec.Kind == RoboticKind.Rotor ? settings.Target ?? 0.0 : ServoMotion.RawTarget(spec, settings),
            KalField.Speed => spec.Kind == RoboticKind.Rotor ? 0.0 : ServoMotion.Speed(spec, settings),
            KalField.TorqueLimit => (settings.TorqueLimit ?? 1.0) * 100.0,
            KalField.DeployAngle => RotorDynamics.CommandedPitch(settings) * bladeRangeDegrees,
            KalField.Locked => settings.Locked ? 1.0 : 0.0,
            KalField.Motor => settings.MotorOn ? 1.0 : 0.0,
            _ => settings.Inverted ? 1.0 : 0.0,
        };
    }
}
