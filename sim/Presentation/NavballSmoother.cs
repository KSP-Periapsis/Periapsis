// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1512: the navball between two physics ticks. At a low tick rate (10 Hz) the snapshot's attitude and marker directions change only
/// when a tick runs, so the ball and its markers stepped. The smoother keeps the inputs of the last two ticks and returns their blend at the
/// same alpha the 3D view uses (<c>RenderBlendAlpha</c>). Pure; the head feeds it the snapshot's inputs, the tick counter and the alpha.
/// </summary>
public sealed class NavballSmoother
{
    /// <summary>Everything the ball and markers read from a snapshot, as directions.</summary>
    public readonly record struct Inputs(Vec3 Forward, Vec3 Up, NavReferenceFrame Frame);

    private Inputs _previous;
    private Inputs _current;
    private long _tick = long.MinValue;
    private bool _hasPrevious;

    /// <summary>Returns the inputs to draw. With no alpha (rails warp, harness) the current inputs pass through and the history is dropped.</summary>
    public Inputs Smooth(in Inputs now, long tickCounter, double? alpha)
    {
        if (alpha is not { } a)
        {
            _hasPrevious = false;
            _current = now;
            _tick = tickCounter;
            return now;
        }
        if (tickCounter != _tick)
        {
            _previous = _current;
            _hasPrevious = _tick != long.MinValue;
            _tick = tickCounter;
        }
        _current = now;
        if (!_hasPrevious)
            return now;
        return Blend(_previous, now, System.Math.Clamp(a, 0.0, 1.0));
    }

    /// <summary>The blend of two input sets: every direction turned along the great circle between its two ends; a target or node that exists at one end only is taken from the end that has it.</summary>
    public static Inputs Blend(in Inputs from, in Inputs to, double t)
    {
        var f = from.Frame;
        var g = to.Frame;
        var frame = new NavReferenceFrame(
            Slerp(f.Right, g.Right, t), Slerp(f.Up, g.Up, t), Slerp(f.Forward, g.Forward, t),
            Slerp(f.Prograde, g.Prograde, t), Slerp(f.Retrograde, g.Retrograde, t),
            Slerp(f.RadialOut, g.RadialOut, t), Slerp(f.RadialIn, g.RadialIn, t),
            Slerp(f.Normal, g.Normal, t), Slerp(f.AntiNormal, g.AntiNormal, t),
            Slerp(f.VesselForward, g.VesselForward, t),
            Optional(f.TargetDirection, g.TargetDirection, t), Optional(f.ManoeuvreDirection, g.ManoeuvreDirection, t));
        return new Inputs(Slerp(from.Forward, to.Forward, t), Slerp(from.Up, to.Up, t), frame);
    }

    private static Vec3? Optional(Vec3? a, Vec3? b, double t) => a is { } x && b is { } y ? Slerp(x, y, t) : b;

    /// <summary>Great-circle interpolation of two directions (length blended linearly; a zero vector falls back to the other end).</summary>
    public static Vec3 Slerp(Vec3 a, Vec3 b, double t)
    {
        var la = a.Magnitude;
        var lb = b.Magnitude;
        if (la < 1e-12) return b;
        if (lb < 1e-12) return a;
        var ua = a / la;
        var ub = b / lb;
        var len = la + (lb - la) * t;
        var dot = System.Math.Clamp(Vec3.Dot(ua, ub), -1.0, 1.0);
        var omega = System.Math.Acos(dot);
        if (omega < 1e-6 || System.Math.PI - omega < 1e-6)
            return t < 0.5 ? a : b;
        var s = System.Math.Sin(omega);
        return (ua * (System.Math.Sin((1 - t) * omega) / s) + ub * (System.Math.Sin(t * omega) / s)) * len;
    }
}
