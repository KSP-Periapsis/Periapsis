// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Scene;

namespace Periapsis.ModHost.Native.Bodies;

/// <summary>
/// Plan 1646: the body-config mod's asteroid groups (<c>Kopernicus { Asteroid { ... } }</c>): per group, its name, <c>spawnGroupMinLimit</c> and
/// <c>spawnGroupMaxLimit</c>, and each <c>Locations { Around { Body { body, semiMajorAxis { minValue maxValue } ... } } }</c> as one group around that
/// body [P: the keys as the pack's configs write them; the group's <c>interval</c>, <c>probability</c>, lifetimes and <c>Size</c> curve are not read, and the
/// mod's own spawner is not run]. Only <c>Around</c> locations are read (the pack writes no other kind); a location missing a range takes the stock
/// spawn's defaults for it (no eccentricity or inclination, any angle).
/// </summary>
public static class KopernicusAsteroids
{
    /// <summary>The groups of <paramref name="system"/>; a group without a body or a semi-major axis range is skipped with a warning.</summary>
    public static IReadOnlyList<SpaceObjectSpawnGroup> Read(ConfigNode system, ICollection<string> warnings)
    {
        var groups = new List<SpaceObjectSpawnGroup>();
        foreach (var asteroid in system.Nodes.Where(n => n.Name == "Asteroid"))
        {
            var name = Value(asteroid, "name") ?? "asteroids";
            var min = (int)(Double(asteroid, "spawnGroupMinLimit") ?? 3);
            var max = System.Math.Max(min, (int)(Double(asteroid, "spawnGroupMaxLimit") ?? 8));
            foreach (var locations in asteroid.Nodes.Where(n => n.Name == "Locations"))
                foreach (var around in locations.Nodes.Where(n => n.Name == "Around"))
                    foreach (var body in around.Nodes.Where(n => n.Name == "Body"))
                    {
                        var bodyName = Value(body, "body");
                        var sma = Range(body, "semiMajorAxis", null);
                        if (bodyName is null || sma is null)
                        {
                            warnings.Add($"[Periapsis] planet pack asteroid group '{name}': a location without a body or a semi-major axis range is skipped");
                            continue;
                        }
                        groups.Add(new SpaceObjectSpawnGroup(name, bodyName, min, max, sma.Value,
                            Range(body, "eccentricity", new ElementRange(0, 0))!.Value,
                            Range(body, "inclination", new ElementRange(0, 0))!.Value,
                            Range(body, "longitudeOfAscendingNode", new ElementRange(0, 360))!.Value,
                            Range(body, "argumentOfPeriapsis", new ElementRange(0, 360))!.Value,
                            Range(body, "meanAnomalyAtEpoch", new ElementRange(0, 360))!.Value));
                    }
        }
        return groups;
    }

    private static ElementRange? Range(ConfigNode body, string key, ElementRange? fallback)
    {
        var node = body.Nodes.FirstOrDefault(n => n.Name == key);
        if (node is null || Double(node, "minValue") is not { } lo || Double(node, "maxValue") is not { } hi)
            return fallback;
        return new ElementRange(System.Math.Min(lo, hi), System.Math.Max(lo, hi));
    }

    private static string? Value(ConfigNode node, string key) => node.GetValues(key) is { Count: > 0 } v ? v[0].Trim() : null;

    private static double? Double(ConfigNode node, string key) =>
        Value(node, key) is { } s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
}
