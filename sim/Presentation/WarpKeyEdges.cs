// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1575: the time-warp keys of a scene that has no flight input (the space centre, the tracking station). Reads the same actions flight does
/// (<c>flight.warp_faster</c>, <c>_alt</c>, <c>flight.warp_slower</c>, <c>flight.warp_reset</c>, <c>_alt</c>) as one press each (a held key warps once, not every frame)
/// and walks the same ladder as flight (<see cref="FlightInputRules.NextWarp(double, bool, bool, bool, bool)"/>).
/// </summary>
public sealed class WarpKeyEdges
{
    private readonly Dictionary<string, bool> _was = new();

    /// <summary>
    /// One frame. <paramref name="isHeld"/> answers whether an action's key is down; <paramref name="physicsModifier"/> is the Alt key. Returns the rate the
    /// keys ask for, or null when no key was pressed this frame. A key held while <paramref name="active"/> is false is remembered, so letting the scene take the
    /// keys back again does not count a key that was already down as a press.
    /// </summary>
    public double? Step(Func<string, bool> isHeld, double current, bool physicsModifier, bool active = true)
    {
        bool Edge(string id)
        {
            var now = isHeld(id);
            _was.TryGetValue(id, out var was);
            _was[id] = now;
            return active && now && !was;
        }
        var faster = Edge("flight.warp_faster") | Edge("flight.warp_faster_alt");
        var slower = Edge("flight.warp_slower");
        var reset = Edge("flight.warp_reset") | Edge("flight.warp_reset_alt");
        if (!faster && !slower && !reset)
            return null;
        return FlightInputRules.NextWarp(current, faster, slower, reset, physicsModifier);
    }
}
