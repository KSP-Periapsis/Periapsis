// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Time;

namespace Periapsis.Sim.Presentation;

using Math = System.Math; // inside the namespace so it wins over the Periapsis.Sim.Math namespace

/// <summary>What <see cref="PhysicsClock.Advance"/> decided for one rendered frame.</summary>
/// <param name="Ticks">How many <c>Step</c> calls to make this frame (0 to <see cref="PhysicsClock.MaxTicksPerFrame"/>).</param>
/// <param name="TickSeconds">Sim seconds of each of those steps (the base tick, or longer when ticks are stretched).</param>
/// <param name="Alpha">Where the picture is between the last two ticks, in [0, 1): 0 is the state before the last tick, 1 would be the state after it.</param>
public readonly record struct PhysicsFrame(int Ticks, double TickSeconds, double Alpha);

/// <summary>
/// The accumulator that turns frame times into whole physics ticks (plan 1485). Pure: no engine, no clock of its own; the head feeds it the real time of each frame.
/// <para>
/// The accumulator holds <b>sim</b> seconds owed (real time times the physics warp). Whole ticks are taken off it and the rest carried, so the same total
/// real time gives the same tick sequence at 30, 60 or 300 frames a second.
/// </para>
/// <para>
/// <b>Cap.</b> A frame never owes more than <see cref="MaxCatchUpSeconds"/> of real time, nor more than <see cref="MaxTicksPerFrame"/> ticks (5 at 50 Hz). The excess is
/// dropped: the game runs in slow motion at a frame time over 100 ms and does not queue a burst after a stall.
/// </para>
/// <para>
/// <b>Physics warp (hybrid, owner 2026-11-04).</b> (a) Warp N runs N times as many ticks per frame, each of the base length, while they fit under the cap: the physics is the
/// physics of 1x. (b) When they do not, the 5 ticks stretch, each up to <see cref="MaxStretch"/> times the base tick, to hold the chosen warp. (c) Beyond that the time
/// rate drops: what still does not fit is dropped. <see cref="Stretched"/> and <see cref="Slowed"/> say which of (b) and (c) the last frame was in.
/// </para>
/// </summary>
public sealed class PhysicsClock
{
    /// <summary>Most real time one frame may owe to physics, seconds (owner 2026-11-04: 0.1 keeps real time down to 10 fps).</summary>
    public const double MaxCatchUpSeconds = 0.1;

    /// <summary>How many times the base tick one tick may be stretched under physics warp.</summary>
    public const double MaxStretch = 2.0;

    private const double Epsilon = 1e-9;

    private double _accumulator;

    /// <summary>
    /// The clock for ticks of <paramref name="tickSeconds"/> (a bad length gives the default tick). <paramref name="referenceTickSeconds"/> is the shortest tick the
    /// session will ever use (plan 1494: the high rate's); the per-frame tick cap is counted in those, so a long low-rate tick under physics warp is not
    /// reported as stretched when the frame still fits the cap. It defaults to the tick itself (a fixed rate).
    /// </summary>
    public PhysicsClock(double tickSeconds, double? referenceTickSeconds = null)
    {
        TickSeconds = Valid(tickSeconds, PhysicsTick.DefaultSeconds);
        var reference = Valid(referenceTickSeconds ?? TickSeconds, TickSeconds);
        MaxTicksPerFrame = Math.Max(2, (int)Math.Floor(MaxCatchUpSeconds / reference + Epsilon));
    }

    private static double Valid(double seconds, double fallback) =>
        seconds > 0.0 && !double.IsNaN(seconds) && !double.IsInfinity(seconds) ? seconds : fallback;

    /// <summary>Length of the base tick now, seconds. It changes only through <see cref="SetTickSeconds"/>, between two frames (plan 1494: the dynamic rate).</summary>
    public double TickSeconds { get; private set; }

    /// <summary>Most ticks one frame runs.</summary>
    public int MaxTicksPerFrame { get; }

    /// <summary>Most real time one frame may owe, seconds: <see cref="MaxCatchUpSeconds"/>, or two ticks when the tick is longer than half of it (a 5 Hz tick is 0.2 s).</summary>
    public double CatchUpCapSeconds => Math.Max(MaxCatchUpSeconds, 2.0 * TickSeconds);

    /// <summary>
    /// Changes the base tick between two frames (plan 1494). What is owed is kept as sim seconds, so nothing is lost or repeated; a tick that fits more than once
    /// now simply runs more than once in the next <see cref="Advance"/>. A bad length keeps the current one.
    /// </summary>
    public void SetTickSeconds(double tickSeconds)
    {
        var next = Valid(tickSeconds, TickSeconds);
        if (Math.Abs(next - TickSeconds) < 1e-12)
            return;
        TickSeconds = next;
        Alpha = Math.Min(_accumulator / TickSeconds, 1.0 - Epsilon);
    }

    /// <summary>The fraction of a tick left over after the last <see cref="Advance"/>, in [0, 1).</summary>
    public double Alpha { get; private set; }

    /// <summary>Sim seconds dropped since the clock was made (frame time over the cap, or a warp that does not fit).</summary>
    public double DroppedSeconds { get; private set; }

    /// <summary>True when the last frame's ticks were longer than the base tick (case b).</summary>
    public bool Stretched { get; private set; }

    /// <summary>The factor the last frame's ticks were stretched by (1 when they were not).</summary>
    public double StretchFactor { get; private set; } = 1.0;

    /// <summary>True when the last frame dropped time (case c, or a frame over the cap at 1x): sim time fell behind the wanted rate.</summary>
    public bool Slowed { get; private set; }

    /// <summary>Sim seconds the last frame wanted (real time clamped to the cap, times warp, plus what was carried).</summary>
    public double LastWantedSeconds { get; private set; }

    /// <summary>Sim seconds the last frame ran.</summary>
    public double LastRanSeconds { get; private set; }

    /// <summary>Ticks the last frame ran.</summary>
    public int LastTicks { get; private set; }

    /// <summary>
    /// Adds a frame's real time and decides this frame's ticks. A zero, negative or NaN delta runs nothing (and keeps the leftover).
    /// <paramref name="warp"/> is the physics warp (1 to 5); anything below 1 counts as 1.
    /// </summary>
    public PhysicsFrame Advance(double realDeltaSeconds, double warp = 1.0)
    {
        Stretched = false;
        StretchFactor = 1.0;
        Slowed = false;
        LastWantedSeconds = 0.0;
        LastRanSeconds = 0.0;
        LastTicks = 0;
        if (double.IsNaN(realDeltaSeconds) || realDeltaSeconds <= 0.0)
            return new PhysicsFrame(0, TickSeconds, Alpha);

        var rate = double.IsNaN(warp) || warp < 1.0 ? 1.0 : warp;
        var real = realDeltaSeconds;
        var cap = CatchUpCapSeconds;
        if (real > cap)
        {
            // A stall (a load, a debugger, a long hitch): the part over the cap is not owed.
            DroppedSeconds += (double.IsInfinity(real) ? 0.0 : real - cap) * rate;
            Slowed = true;
            real = cap;
        }
        _accumulator += real * rate;
        LastWantedSeconds = _accumulator;

        var whole = (int)Math.Floor(_accumulator / TickSeconds + Epsilon);
        var ticks = whole;
        var length = TickSeconds;
        if (whole > MaxTicksPerFrame)
        {
            ticks = MaxTicksPerFrame;
            // (b) stretch the ticks to hold the warp, up to MaxStretch.
            length = Math.Min(_accumulator / ticks, TickSeconds * MaxStretch);
            if (length > TickSeconds * (1.0 + Epsilon))
            {
                Stretched = true;
                StretchFactor = length / TickSeconds;
            }
            else
                length = TickSeconds;
            _accumulator -= ticks * length;
            // (c) what still does not fit is dropped; a leftover under one tick is carried as in the unstretched case.
            if (_accumulator >= TickSeconds - Epsilon)
            {
                DroppedSeconds += _accumulator;
                Slowed = true;
                _accumulator = 0.0;
            }
        }
        else
            _accumulator -= whole * TickSeconds;

        if (_accumulator < 0.0)
            _accumulator = 0.0;
        Alpha = Math.Min(_accumulator / TickSeconds, 1.0 - Epsilon);
        LastTicks = ticks;
        LastRanSeconds = ticks * length;
        return new PhysicsFrame(ticks, length, Alpha);
    }

    /// <summary>
    /// Empties the accumulator and sets <see cref="Alpha"/> to 0: stepping is not allowed (a hold, a pause, a scene change, a quickload) or resumes, or the warp
    /// crossed between physics and rails. The accumulator never counts time during which no step was allowed. The dropped-seconds total is kept.
    /// </summary>
    public void Reset()
    {
        _accumulator = 0.0;
        Alpha = 0.0;
        Stretched = false;
        StretchFactor = 1.0;
        Slowed = false;
        LastTicks = 0;
        LastWantedSeconds = 0.0;
        LastRanSeconds = 0.0;
    }
}
