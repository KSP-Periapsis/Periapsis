// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// Where a resource is found (plan 208 M2, docs/25 §5): the <c>GLOBAL_RESOURCE</c> and <c>PLANETARY_RESOURCE</c> nodes of the
/// install's resource configs. The install describes a distribution (presence, min and max in percent, variance, dispersal),
/// not a value for any place. <see cref="TryGetDistribution"/> gives it (a body's own entry, else the global one); the value at a
/// position is the owner's seeded field (plan 684, <c>ResourceAbundanceField</c>). <see cref="Fraction"/> is the midpoint of min
/// and max as a fraction [H], kept for tools. Stock <c>Ore</c>: global 1..15 gives 0.08, the two zeroed bodies give 0.
/// </summary>
public sealed class ResourceAbundanceTable
{
    private readonly Dictionary<(string Resource, string? Body), AbundanceDistribution> _entries;

    private ResourceAbundanceTable(Dictionary<(string Resource, string? Body), AbundanceDistribution> entries) =>
        _entries = entries;

    /// <summary>An empty table: every abundance is 0.</summary>
    public static ResourceAbundanceTable Empty => new(new());

    /// <summary>A table for one resource given directly (tests, tools): a global range in percent and per-body ranges.</summary>
    public static ResourceAbundanceTable Create(
        string resource, (double Min, double Max)? global, IReadOnlyDictionary<string, (double Min, double Max)>? byBody = null)
    {
        var d = new Dictionary<(string Resource, string? Body), AbundanceDistribution>();
        if (global is { } g)
            d[(resource, null)] = AbundanceDistribution.FromRange(g.Min, g.Max);
        if (byBody is not null)
            foreach (var kv in byBody)
                d[(resource, kv.Key)] = AbundanceDistribution.FromRange(kv.Value.Min, kv.Value.Max);
        return new ResourceAbundanceTable(d);
    }

    /// <summary>A table with full distributions for one resource (tests, tools).</summary>
    public static ResourceAbundanceTable CreateDistributions(
        string resource, AbundanceDistribution? global, IReadOnlyDictionary<string, AbundanceDistribution>? byBody = null)
    {
        var d = new Dictionary<(string Resource, string? Body), AbundanceDistribution>();
        if (global is { } g)
            d[(resource, null)] = g;
        if (byBody is not null)
            foreach (var kv in byBody)
                d[(resource, kv.Key)] = kv.Value;
        return new ResourceAbundanceTable(d);
    }

    /// <summary>The resources the table has a distribution for (plan 685: what an orbital survey maps), sorted.</summary>
    public IReadOnlyList<string> ResourceNames => _entries.Keys.Select(k => k.Resource).Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.Ordinal).ToList();

    /// <summary>Number of distribution entries held (docs/25: 3 for <c>Ore</c>).</summary>
    public int Count => _entries.Count;

    /// <summary>
    /// The distribution that applies to <paramref name="resource"/> on a body (plan 684): the body's own entry, else the global
    /// one. False when neither exists.
    /// </summary>
    public bool TryGetDistribution(string resource, string? bodyName, out AbundanceDistribution distribution)
    {
        if (bodyName is not null && _entries.TryGetValue((resource, bodyName), out distribution))
            return true;
        return _entries.TryGetValue((resource, null), out distribution);
    }

    /// <summary>
    /// Abundance of <paramref name="resource"/> at a body, as a fraction of 1: (min+max)/200 of the body's own entry,
    /// else of the global one, else 0 [H]; 0 where the distribution says none.
    /// </summary>
    public double Fraction(string resource, string? bodyName)
    {
        if (TryGetDistribution(resource, bodyName, out var d) && !d.IsNone)
            return System.Math.Max(0.0, (d.MinAbundance + d.MaxAbundance) / 200.0);
        return 0.0;
    }

    /// <summary>Read every distribution node under <paramref name="directory"/> (all <c>*.cfg</c>; the first entry per resource and body wins).</summary>
    public static ResourceAbundanceTable FromDirectory(string directory)
    {
        Guard.ThrowIfNull(directory);
        if (!Directory.Exists(directory))
            return new ResourceAbundanceTable(new Dictionary<(string Resource, string? Body), AbundanceDistribution>());
        return FromDatabase(Periapsis.Data.Content.ConfigDatabase.Build(directory));
    }

    /// <summary>Plan 625: the distribution nodes of an already-parsed database (every folder; the first entry per resource and body wins).</summary>
    public static ResourceAbundanceTable FromDatabase(Periapsis.Data.Content.ConfigDatabase database)
    {
        Guard.ThrowIfNull(database);
        var entries = new Dictionary<(string Resource, string? Body), AbundanceDistribution>();
        foreach (var file in database.ParsedFiles)
        {
            try
            {
                Collect(file.File!.Nodes, entries);
            }
            catch
            {
                // Isolate per-file errors, as the density scan does.
            }
        }
        return new ResourceAbundanceTable(entries);
    }

    /// <summary>Read the distribution nodes of a config text (tests).</summary>
    public static ResourceAbundanceTable FromText(string configText)
    {
        var result = ConfigParser.Parse(configText);
        var entries = new Dictionary<(string Resource, string? Body), AbundanceDistribution>();
        if (result.Success && result.File is not null)
            Collect(result.File.Nodes, entries);
        return new ResourceAbundanceTable(entries);
    }

    private static void Collect(
        IEnumerable<ConfigNode> nodes, Dictionary<(string Resource, string? Body), AbundanceDistribution> entries)
    {
        foreach (var n in nodes)
        {
            var global = string.Equals(n.Name, "GLOBAL_RESOURCE", StringComparison.Ordinal);
            var planetary = string.Equals(n.Name, "PLANETARY_RESOURCE", StringComparison.Ordinal);
            if (global || planetary)
            {
                var res = n.GetValues("ResourceName");
                var body = n.GetValues("PlanetName");
                if (res.Count > 0 && !string.IsNullOrWhiteSpace(res[0]) && (global || body.Count > 0))
                {
                    double min = 0.0, max = 0.0, presence = 100.0, variance = 50.0, dispersal = 3.0;
                    // The values sit in a Distribution child (docs/25 §5) or, failing that, on the node itself.
                    var holder = n.Nodes.FirstOrDefault(c => string.Equals(c.Name, "Distribution", StringComparison.Ordinal)) ?? n;
                    TryReadNumber(holder, "MinAbundance", ref min);
                    TryReadNumber(holder, "MaxAbundance", ref max);
                    TryReadNumber(holder, "PresenceChance", ref presence);
                    TryReadNumber(holder, "Variance", ref variance);
                    TryReadNumber(holder, "Dispersal", ref dispersal);
                    var key = (res[0].Trim(), global ? null : body[0].Trim());
                    if (!entries.ContainsKey(key))
                        entries[key] = new AbundanceDistribution(presence, min, max, variance, dispersal);
                }
            }
            Collect(n.Nodes, entries);
        }
    }

    private static void TryReadNumber(ConfigNode node, string key, ref double value)
    {
        var v = node.GetValues(key);
        if (v.Count > 0 && double.TryParse(v[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d)
            && !double.IsNaN(d) && !double.IsInfinity(d))
            value = d;
    }
}

/// <summary>
/// One <c>Distribution</c> node of a resource config (docs/25 §5, §11): <c>PresenceChance</c>, <c>MinAbundance</c> and
/// <c>MaxAbundance</c> in percent, <c>Variance</c> and <c>Dispersal</c> as stored. What the last two do is the owner's design
/// (plan 684, <c>ResourceAbundanceField</c>), not a reading of the original.
/// </summary>
public readonly record struct AbundanceDistribution(
    double PresenceChance, double MinAbundance, double MaxAbundance, double Variance, double Dispersal)
{
    /// <summary>A distribution from a range alone, with the stock <c>Ore</c> presence, variance and dispersal (100, 50, 3).</summary>
    public static AbundanceDistribution FromRange(double min, double max) => new(100.0, min, max, 50.0, 3.0);

    /// <summary>True when nothing is found anywhere: no presence or no upper bound.</summary>
    public bool IsNone => PresenceChance <= 0.0 || MaxAbundance <= 0.0;
}
