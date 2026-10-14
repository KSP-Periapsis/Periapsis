// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Bodies;

/// <summary>
/// Free-play static multi-body inertial layout (toy demo hierarchy — not stock ephemerides).
/// Positions are absolute in a shared inertial frame. Parent links on <see cref="BodyRecord"/>
/// still drive SOI depth.
/// </summary>
public static class BodyLayout
{
    /// <summary>Planet (id 2) centre on +X from root (m).</summary>
    public const double DemoPlanetOffsetX = 12e6;

    /// <summary>Moon (id 3) offset from planet centre on +X (m); inside planet SOI, moon SOI distinct.</summary>
    public const double DemoMoonFromPlanetX = 5e6;

    /// <summary>
    /// Build inertial centres for a demo-style catalogue:
    /// root → origin; body 2 → (+DemoPlanetOffsetX,0,0); body 3 → planet + (+DemoMoonFromPlanetX,0,0).
    /// Other bodies without special ids sit at origin if root, else next to parent if parent known, else origin.
    /// </summary>
    public static IReadOnlyDictionary<int, Vec3> DemoLayout(IReadOnlyList<BodyRecord> bodies)
    {
        Guard.ThrowIfNull(bodies);
        var map = new Dictionary<int, Vec3>();
        var byId = new Dictionary<int, BodyRecord>();
        foreach (var b in bodies)
            byId[b.Id] = b;

        // Roots first
        foreach (var b in bodies)
        {
            if (b.ParentId is null)
                map[b.Id] = Vec3.Zero;
        }

        // Known demo hierarchy
        if (byId.ContainsKey(1))
            map[1] = Vec3.Zero;
        if (byId.ContainsKey(2))
            map[2] = new Vec3(DemoPlanetOffsetX, 0, 0);
        if (byId.ContainsKey(3) && map.TryGetValue(2, out var planetCentre))
            map[3] = planetCentre + new Vec3(DemoMoonFromPlanetX, 0, 0);
        else if (byId.ContainsKey(3))
            map[3] = new Vec3(DemoPlanetOffsetX + DemoMoonFromPlanetX, 0, 0);

        // Any remaining: parent-relative 0 offset (co-located with parent) or origin
        foreach (var b in bodies)
        {
            if (map.ContainsKey(b.Id))
                continue;
            if (b.ParentId is int p && map.TryGetValue(p, out var pc))
                map[b.Id] = pc;
            else
                map[b.Id] = Vec3.Zero;
        }

        return map;
    }

    /// <summary>
    /// Inertial position of a body-relative state: centre(dominant) + r_rel.
    /// </summary>
    public static Vec3 ToInertial(
        int dominantBodyId,
        Vec3 relativePosition,
        IReadOnlyDictionary<int, Vec3> bodyPositionsInertial)
    {
        if (!bodyPositionsInertial.TryGetValue(dominantBodyId, out var centre))
            throw new ArgumentException($"Missing position for body {dominantBodyId}.");
        return centre + relativePosition;
    }
}
