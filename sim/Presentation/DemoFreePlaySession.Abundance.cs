// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Resources;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 684 (docs/25 §11): the game's ore abundance field in the session. The per-game seed lives in <see cref="World.World.ResourceScenario"/> (made at random
/// for a new game, read from a save), the field is <see cref="ResourceAbundanceField"/> over the install's distribution nodes, the difficulty's
/// <c>ResourceAbundance</c> multiplies it [H]. The value at a vessel's position is worked out when a drill run or a window asks and kept while the vessel
/// sits still, so it costs nothing per frame.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>Smaller than any move that could change the field (about 6 m on a body of 600 km radius, far below the field's feature size).</summary>
    private const double AbundanceCacheRadians = 1e-5;

    private readonly Dictionary<(int Vessel, string Resource), AbundanceCacheEntry> _abundanceCache = new();

    private readonly record struct AbundanceCacheEntry(ResourceAbundanceTable Table, int Seed, int BodyId, Vec3 Direction, double Fraction);

    /// <summary>
    /// The game's abundance seed. A save's own is used; a game with none (a new game, or a save from before plan 684) gets a random one the first time it is asked
    /// and keeps it in the save.
    /// </summary>
    public int ResourceSeed
    {
        get
        {
            if (ResourceScenarioNode.TryReadSeed(World.ResourceScenario, out var seed))
                return seed;
            seed = ResourceAbundanceField.NewSeed();
            World.ResourceScenario = ResourceScenarioNode.Create(seed);
            return seed;
        }
    }

    /// <summary>Starts the game on a given seed (tests, tools, a harness): a fresh scenario node with the stock <c>MaxDeltaTime</c>.</summary>
    public void SetResourceSeed(int seed)
    {
        World.ResourceScenario = ResourceScenarioNode.Create(System.Math.Max(0, seed));
        _abundanceCache.Clear();
    }

    /// <summary>Takes a loaded save's resource scenario as it is (every key kept).</summary>
    public void LoadResourceScenario(ConfigNode node)
    {
        World.ResourceScenario = node;
        _scanStore = null; // plan 1402: the scan coverage is read again from the loaded scenario
        _abundanceCache.Clear();
    }

    /// <summary>The abundance (fraction of 1, difficulty multiplier applied) of a resource where a vessel sits; 0 with no table or none on the body.</summary>
    public double AbundanceAt(WorldVessel entry, string resource)
    {
        if (ResourceAbundance is not { } table)
            return 0.0;
        var found = false;
        BodyRecord body = default;
        var bodyId = entry.Vessel.DominantBodyId;
        foreach (var b in World.Bodies)
            if (b.Id == bodyId)
            {
                body = b;
                found = true;
                break;
            }
        var bodyName = body.Name ?? string.Empty;
        if (!found || !table.TryGetDistribution(resource, bodyName, out var distribution) || distribution.IsNone)
            return 0.0;

        var direction = BodyFixedDirectionOf(entry, body);
        var vesselIndex = IndexOfVessel(entry);
        var seed = ResourceSeed;
        if (vesselIndex >= 0 && _abundanceCache.TryGetValue((vesselIndex, resource), out var cached)
            && ReferenceEquals(cached.Table, table) && cached.Seed == seed && cached.BodyId == body.Id
            && (cached.Direction - direction).Magnitude < AbundanceCacheRadians)
            return cached.Fraction * ResourceAbundanceMultiplier;

        var fraction = ResourceAbundanceField.FractionAt(seed, bodyName, resource, distribution, direction);
        if (vesselIndex >= 0)
            _abundanceCache[(vesselIndex, resource)] = new AbundanceCacheEntry(table, seed, body.Id, direction, fraction);
        return fraction * ResourceAbundanceMultiplier;
    }

    private int IndexOfVessel(WorldVessel entry)
    {
        var vessels = World.Vessels;
        for (var i = 0; i < vessels.Count; i++)
            if (ReferenceEquals(vessels[i].Vessel, entry.Vessel)) // plan 728: WorldVessel is a record struct (a copy is never ReferenceEquals); its RailsVessel is the entry's identity
                return i;
        return -1;
    }

    public int AbundanceCacheCount => _abundanceCache.Count;

    public static Vec3 BodyFixedDirectionOf(WorldVessel entry, BodyRecord body)
    {
        var fixedPoint = entry.LandedBodyFixed
            ?? BodyFixedFrame.FromInertial(entry.Vessel.RelativeState(body.Mu).Position, body.RotationAngleAt(entry.Vessel.UniversalTime));
        var length = fixedPoint.Magnitude;
        return length > 0.0 ? fixedPoint / length : Vec3.UnitX;
    }

    /// <summary>
    /// The abundance of a resource at a latitude and longitude of a body (percent shown by the caller as x100), for a scanner, a map or a test; 0 where none.
    /// The difficulty multiplier is applied.
    /// </summary>
    public double AbundanceAtLatLon(string bodyName, string resource, double latitudeRadians, double longitudeRadians)
    {
        if (ResourceAbundance is not { } table || !table.TryGetDistribution(resource, bodyName, out var distribution) || distribution.IsNone)
            return 0.0;
        return ResourceAbundanceField.FractionAtLatLon(ResourceSeed, bodyName, resource, distribution, latitudeRadians, longitudeRadians)
            * ResourceAbundanceMultiplier;
    }

    /// <summary>The player message for a drill that cannot run here: the install's text (<c>#autoLOC_6001069</c>) with the threshold in percent, else ours.</summary>
    internal string BelowThresholdText(double thresholdFraction)
    {
        const string Key = "#autoLOC_6001069";
        var percent = (thresholdFraction * 100.0).ToString("0.##", CultureInfo.InvariantCulture);
        const string Language = PartNameResolver.DefaultLanguage;
        if (Localization is { } loc && loc.KeyExists(Language, Key))
        {
            var text = loc.Resolve(Language, Key);
            if (!string.IsNullOrWhiteSpace(text) && text.Contains("<<1>>", StringComparison.Ordinal))
                return text.Replace("<<1>>", percent, StringComparison.Ordinal);
        }
        return "Insufficient resource abundance - need at least " + percent + "%";
    }
}
