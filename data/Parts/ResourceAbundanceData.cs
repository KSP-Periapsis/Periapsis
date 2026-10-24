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
/// install's resource configs. The install describes a distribution (min and max in percent), not a value for any place, so
/// <see cref="Fraction"/> is a simplification [H]: a body's own entry if it has one, else the global one; the midpoint of
/// min and max as a fraction. Stock <c>Ore</c>: global 1..15 gives 0.08, the two zeroed bodies give 0.
/// </summary>
public sealed class ResourceAbundanceTable
{
    private readonly Dictionary<(string Resource, string? Body), (double Min, double Max)> _entries;

    private ResourceAbundanceTable(Dictionary<(string Resource, string? Body), (double Min, double Max)> entries) =>
        _entries = entries;

    /// <summary>An empty table: every abundance is 0.</summary>
    public static ResourceAbundanceTable Empty => new(new());

    /// <summary>A table for one resource given directly (tests, tools): a global range in percent and per-body ranges.</summary>
    public static ResourceAbundanceTable Create(
        string resource, (double Min, double Max)? global, IReadOnlyDictionary<string, (double Min, double Max)>? byBody = null)
    {
        var d = new Dictionary<(string Resource, string? Body), (double Min, double Max)>();
        if (global is { } g)
            d[(resource, null)] = g;
        if (byBody is not null)
            foreach (var kv in byBody)
                d[(resource, kv.Key)] = kv.Value;
        return new ResourceAbundanceTable(d);
    }

    /// <summary>Number of distribution entries held (docs/25: 3 for <c>Ore</c>).</summary>
    public int Count => _entries.Count;

    /// <summary>
    /// Abundance of <paramref name="resource"/> at a body, as a fraction of 1: (min+max)/200 of the body's own entry,
    /// else of the global one, else 0 [H].
    /// </summary>
    public double Fraction(string resource, string? bodyName)
    {
        (double Min, double Max) range;
        if (bodyName is not null && _entries.TryGetValue((resource, bodyName), out range)
            || _entries.TryGetValue((resource, null), out range))
            return System.Math.Max(0.0, (range.Min + range.Max) / 200.0);
        return 0.0;
    }

    /// <summary>Read every distribution node under <paramref name="directory"/> (all <c>*.cfg</c>; the first entry per resource and body wins).</summary>
    public static ResourceAbundanceTable FromDirectory(string directory)
    {
        Guard.ThrowIfNull(directory);
        if (!Directory.Exists(directory))
            return new ResourceAbundanceTable(new Dictionary<(string Resource, string? Body), (double Min, double Max)>());
        return FromDatabase(Periapsis.Data.Content.ConfigDatabase.Build(directory));
    }

    /// <summary>Plan 625: the distribution nodes of an already-parsed database (every folder; the first entry per resource and body wins).</summary>
    public static ResourceAbundanceTable FromDatabase(Periapsis.Data.Content.ConfigDatabase database)
    {
        Guard.ThrowIfNull(database);
        var entries = new Dictionary<(string Resource, string? Body), (double Min, double Max)>();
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
        var entries = new Dictionary<(string Resource, string? Body), (double Min, double Max)>();
        if (result.Success && result.File is not null)
            Collect(result.File.Nodes, entries);
        return new ResourceAbundanceTable(entries);
    }

    private static void Collect(
        IEnumerable<ConfigNode> nodes, Dictionary<(string Resource, string? Body), (double Min, double Max)> entries)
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
                    double min = 0.0, max = 0.0;
                    // The values sit in a Distribution child (docs/25 §5) or, failing that, on the node itself.
                    var holder = n.Nodes.FirstOrDefault(c => string.Equals(c.Name, "Distribution", StringComparison.Ordinal)) ?? n;
                    TryReadNumber(holder, "MinAbundance", ref min);
                    TryReadNumber(holder, "MaxAbundance", ref max);
                    var key = (res[0].Trim(), global ? null : body[0].Trim());
                    if (!entries.ContainsKey(key))
                        entries[key] = (min, max);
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
