// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;

namespace Periapsis.Data.Scene;

/// <summary>Plan 1646: a range a spawned object's orbital element is drawn from, uniformly [H].</summary>
public readonly record struct ElementRange(double Min, double Max)
{
    /// <summary>The value at <paramref name="unit"/> (0 to 1) along the range.</summary>
    public double At(double unit) => Min + (Max - Min) * unit;
}

/// <summary>
/// Plan 1646: a group of space objects a planet pack spawns around one of its bodies (the body-config mod's asteroid config): the body, how many untracked
/// objects the group keeps, and the ranges of the orbital elements (metres, degrees; the mean anomaly in degrees).
/// </summary>
public sealed record SpaceObjectSpawnGroup(
    string Name,
    string BodyName,
    int MinUntracked,
    int MaxUntracked,
    ElementRange SemiMajorAxis,
    ElementRange Eccentricity,
    ElementRange Inclination,
    ElementRange LongitudeOfAscendingNode,
    ElementRange ArgumentOfPeriapsis,
    ElementRange MeanAnomalyAtEpoch);

/// <summary>Plan 1646: the installed body system sources' space object groups, read once per config database. Empty without a source.</summary>
public static class SpaceObjectSpawnGroups
{
    private static readonly object Gate = new();
    private static ConfigDatabase? _database;
    private static IReadOnlyList<SpaceObjectSpawnGroup> _groups = Array.Empty<SpaceObjectSpawnGroup>();

    /// <summary>The groups of <paramref name="database"/> (once per database). A source that throws is reported and skipped.</summary>
    public static IReadOnlyList<SpaceObjectSpawnGroup> ForDatabase(ConfigDatabase database, Action<string>? warn = null)
    {
        Guard.ThrowIfNull(database);
        lock (Gate)
        {
            if (ReferenceEquals(_database, database))
                return _groups;
            var all = new List<SpaceObjectSpawnGroup>();
            var warnings = new List<string>();
            foreach (var source in BodySystemSources.Installed)
            {
                try
                {
                    if (source.SpaceObjectGroups(database, warnings) is { } groups)
                        all.AddRange(groups);
                }
                catch (Exception ex)
                {
                    warnings.Add($"[Periapsis] body system source {source.GetType().Name} failed on its space object groups: {ex.Message}");
                }
            }
            foreach (var w in warnings)
                warn?.Invoke(w);
            _database = database;
            _groups = all;
            return all;
        }
    }

    /// <summary>The groups of the install's config database; empty with no source installed or no GameData folder.</summary>
    public static IReadOnlyList<SpaceObjectSpawnGroup> ForInstall(string installRoot, Action<string>? warn = null)
    {
        if (BodySystemSources.Installed.Count == 0 || !Directory.Exists(Path.Combine(installRoot, "GameData")))
            return Array.Empty<SpaceObjectSpawnGroup>();
        return ForDatabase(ConfigDatabase.ForInstall(installRoot), warn);
    }
}
