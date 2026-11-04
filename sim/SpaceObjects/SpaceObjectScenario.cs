// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Globalization;
using System.Linq;
using Periapsis.Data.Config;

namespace Periapsis.Sim.SpaceObjects;

/// <summary>
/// Plan 688: the spawner's two numbers, kept as a <c>SPACEOBJECTS</c> child of the resource scenario node (as plan 685 keeps the surveys), so a game saves and loads them without
/// a new save section. The names are ours [H]: the install saves a <c>NextSpawnTime</c> in a <c>SentinelScenario</c> node and a <c>lastSeed</c> in the discoverable-objects scenario
/// (docs/41 §2.4) but defines no rule that sets either, so a stock save's are left alone and ours are separate.
/// </summary>
public static class SpaceObjectScenario
{
    /// <summary>The child node's name.</summary>
    public const string NodeName = "SPACEOBJECTS";

    /// <summary>The next time an object may be spawned (universal time), or NaN before the first spawn pass of a game.</summary>
    public static double ReadNextSpawn(ConfigNode? scenario)
    {
        var value = Read(scenario, "nextSpawnUt");
        return value is { } text && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var ut) ? ut : double.NaN;
    }

    /// <summary>How many objects the game has spawned so far; the index of the next one (never reused, so a spawned-and-removed rock does not come back).</summary>
    public static int ReadSpawnCount(ConfigNode? scenario)
    {
        var value = Read(scenario, "spawned");
        return value is { } text && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= 0 ? n : 0;
    }

    /// <summary>Records the spawner's state (the node is edited in place).</summary>
    public static void Write(ConfigNode scenario, double nextSpawnUt, int spawned)
    {
        var node = scenario.Nodes.FirstOrDefault(n => string.Equals(n.Name, NodeName, StringComparison.Ordinal));
        if (node is null)
        {
            node = new ConfigNode(NodeName);
            scenario.Add(node);
        }
        node.Children.RemoveAll(e => e is not ConfigPair p || p.Key is not TelescopeKey); // the telescopes' switches (plan 1465) stay
        node.Add(new ConfigPair("nextSpawnUt", ConfigWriter.FormatFloat(nextSpawnUt)));
        node.Add(new ConfigPair("spawned", spawned.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>The key of a switched-on survey telescope's vessel id (plan 1465; ours [H]); one pair per telescope.</summary>
    public const string TelescopeKey = "telescopeOn";

    /// <summary>Whether the vessel with this id has its survey telescope switched on.</summary>
    public static bool IsTelescopeOn(ConfigNode? scenario, string pid)
    {
        var node = scenario?.Nodes.FirstOrDefault(n => string.Equals(n.Name, NodeName, StringComparison.Ordinal));
        return node is not null && node.GetValues(TelescopeKey).Any(v => string.Equals(v.Trim(), pid, StringComparison.Ordinal));
    }

    /// <summary>Switches a vessel's survey telescope on or off (the node is edited in place).</summary>
    public static void SetTelescope(ConfigNode scenario, string pid, bool on)
    {
        var node = scenario.Nodes.FirstOrDefault(n => string.Equals(n.Name, NodeName, StringComparison.Ordinal));
        if (node is null)
        {
            node = new ConfigNode(NodeName);
            scenario.Add(node);
        }
        node.Children.RemoveAll(e => e is ConfigPair p && p.Key == TelescopeKey && string.Equals(p.Value.Trim(), pid, StringComparison.Ordinal));
        if (on)
            node.Add(new ConfigPair(TelescopeKey, pid));
    }

    /// <summary>The wait to the next spawn, in seconds [P]: a draw in the band the saved <c>NextSpawnTime</c>s show ahead of the clock (626 to 25,626 s).</summary>
    public static double NextInterval(int gameSeed, int spawned) =>
        SpaceObjectRules.SpawnIntervalMinSeconds
        + (SpaceObjectRules.SpawnIntervalMaxSeconds - SpaceObjectRules.SpawnIntervalMinSeconds) * SpaceObjectRules.Unit(gameSeed, 0x5BA3E1UL + (ulong)spawned);

    /// <summary>
    /// How many objects a spawn pass makes [H]: enough to bring the untracked count up to <see cref="SpaceObjectRules.HomeMinUntracked"/> at once (a new game or a quiet stretch),
    /// and one more once the spawn time has come while the count is under <see cref="SpaceObjectRules.HomeMaxUntracked"/>. Never more than the maximum in all.
    /// </summary>
    public static int SpawnsDue(double universalTime, int untracked, double nextSpawnUt, int surveyTelescopes = 0)
    {
        // Plan 790: each active survey telescope raises the ceiling (the install's perSentinelSpawnGroupMaxLimit).
        var max = SpaceObjectRules.HomeMaxUntracked + System.Math.Max(0, surveyTelescopes) * SpaceObjectRules.PerSurveyTelescopeUntracked;
        var due = System.Math.Max(0, SpaceObjectRules.HomeMinUntracked - untracked);
        if (due == 0 && (double.IsNaN(nextSpawnUt) || universalTime >= nextSpawnUt) && untracked < max)
            due = 1;
        return System.Math.Min(due, max - untracked);
    }

    /// <summary>
    /// Plan 799: whether spawn number <paramref name="spawned"/> is a comet: a draw of the game's seed against <see cref="CometRules.SpawnChance"/> for the comets there are
    /// (<paramref name="untrackedComets"/>) of the allowance <see cref="CometRules.MaxComets"/> gives for the ceiling of untracked objects now (<paramref name="maxUntracked"/>) [C].
    /// </summary>
    public static bool SpawnsComet(int gameSeed, int spawned, int untrackedComets, int maxUntracked) =>
        SpaceObjectRules.Unit(gameSeed, 0xC0E7C0E7UL + (ulong)spawned) < CometRules.SpawnChance(untrackedComets, CometRules.MaxComets(maxUntracked));

    /// <summary>
    /// Plan 806: whether a freshly made object may enter the world: its orbit is finite and about the star, and it never comes nearer the star than a fiftieth of the home body's distance, so it can
    /// not be put at the star's centre by a zero or NaN orbit, nor on the home body's own surface frame. A spawned object that fails is dropped (its number is still used).
    /// </summary>
    public static bool IsSafeToSpawn(AsteroidState rock, int starBodyId, double homeSemiMajorAxis)
    {
        var o = rock.Orbit;
        if (o.BodyRefId != starBodyId || !double.IsFinite(o.SemiMajorAxis) || !double.IsFinite(o.Eccentricity) || !double.IsFinite(o.MeanAnomaly)
            || !double.IsFinite(o.Inclination) || !double.IsFinite(o.ArgumentOfPeriapsis) || !double.IsFinite(o.LongitudeOfAscendingNode) || o.SemiMajorAxis == 0.0)
            return false;
        var periapsis = o.SemiMajorAxis * (1.0 - o.Eccentricity);
        return double.IsFinite(periapsis) && System.Math.Abs(periapsis) >= 0.02 * homeSemiMajorAxis;
    }

    private static string? Read(ConfigNode? scenario, string key)
    {
        var node = scenario?.Nodes.FirstOrDefault(n => string.Equals(n.Name, NodeName, StringComparison.Ordinal));
        var values = node?.GetValues(key);
        return values is { Count: > 0 } ? values[0].Trim() : null;
    }
}
