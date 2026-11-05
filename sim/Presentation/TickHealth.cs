// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Presentation;

/// <summary>How well the physics tick keeps up with the chosen time rate (plan 1486). Ordered by severity.</summary>
public enum TickHealthState
{
    /// <summary>Every tick is the base tick and sim time runs at the chosen rate.</summary>
    Normal = 0,

    /// <summary>Ticks are stretched (doubled) to hold a physics warp: the rate is held, the steps are coarser.</summary>
    Stretched = 1,

    /// <summary>Sim time runs slower than the chosen rate (time was dropped).</summary>
    Slowed = 2,
}

/// <summary>
/// The marker colour state from <see cref="DemoFreePlaySession.PhysicsTicksStretched"/> and <see cref="DemoFreePlaySession.PhysicsTimeSlowed"/>, without flicker: a worse state
/// shows at once, a better one only after the raw state has been that good for <see cref="HoldSeconds"/>. Pure: the caller gives the clock (any monotonic seconds).
/// </summary>
public sealed class TickHealthFilter
{
    /// <summary>How long the raw state must stay better than the shown one before the shown one improves.</summary>
    public const double HoldSeconds = 0.5;

    private double _worseUntil;
    private bool _started;

    /// <summary>The state to show now.</summary>
    public TickHealthState State { get; private set; }

    /// <summary>The raw state of one frame: slowed beats stretched.</summary>
    public static TickHealthState Raw(bool stretched, bool slowed) =>
        slowed ? TickHealthState.Slowed : stretched ? TickHealthState.Stretched : TickHealthState.Normal;

    /// <summary>Feeds one frame's raw state at <paramref name="nowSeconds"/> and returns the state to show.</summary>
    public TickHealthState Update(double nowSeconds, TickHealthState raw)
    {
        if (!_started)
        {
            _started = true;
            _worseUntil = nowSeconds;
        }
        if (raw >= State)
        {
            // Equal or worse: show it, and restart the hold (the shown state was still true this frame).
            State = raw;
            _worseUntil = nowSeconds + HoldSeconds;
        }
        else if (nowSeconds >= _worseUntil)
        {
            // Better for the whole hold: step to the raw state.
            State = raw;
            _worseUntil = nowSeconds + HoldSeconds;
        }
        return State;
    }

    /// <summary>Back to normal (a new flight, a scene change).</summary>
    public void Reset()
    {
        State = TickHealthState.Normal;
        _started = false;
    }
}
