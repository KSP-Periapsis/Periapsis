// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Craft;

/// <summary>
/// One <c>PART</c> node from a <c>.craft</c> document (docs/01 §12.6).
/// Structure only — no attachment math, no flight spawn.
/// </summary>
public sealed class CraftPart
{
    public CraftPart(
        string partValue,
        IReadOnlyList<ConfigPair> pairs,
        IReadOnlyList<ConfigNode> childNodes,
        IReadOnlyList<ConfigElement> elements)
    {
        PartValue = partValue ?? throw new ArgumentNullException(nameof(partValue));
        Pairs = pairs ?? throw new ArgumentNullException(nameof(pairs));
        ChildNodes = childNodes ?? throw new ArgumentNullException(nameof(childNodes));
        Elements = elements ?? throw new ArgumentNullException(nameof(elements));
    }

    /// <summary>Raw <c>part</c> pair value, e.g. <c>mk1pod.v2_4292451412</c>.</summary>
    public string PartValue { get; }

    /// <summary>All pairs on this PART in document order (duplicates kept).</summary>
    public IReadOnlyList<ConfigPair> Pairs { get; }

    /// <summary>Child nodes (MODULE, RESOURCE, …) as opaque subtrees.</summary>
    public IReadOnlyList<ConfigNode> ChildNodes { get; }

    /// <summary>Full ordered element list (pairs + nodes) of the PART body.</summary>
    public IReadOnlyList<ConfigElement> Elements { get; }

    /// <summary>This part's own flag url (<c>flag</c>, plan 350; a saved vessel's part carries it, a stock <c>.craft</c> does not), or null.</summary>
    public string? Flag => GetFirst("flag") is { } flag && flag.Trim().Length > 0 ? flag.Trim() : null;

    /// <summary>All <c>link</c> values in document order.</summary>
    public IReadOnlyList<string> Links => GetValues("link");

    /// <summary>All <c>attN</c> raw strings in document order (unparsed).</summary>
    public IReadOnlyList<string> AttachmentNodes => GetValues("attN");

    /// <summary>Parsed <c>pos</c> as three doubles when present and well-formed; else null.</summary>
    public double[]? Position => TryParseDoubles(GetFirst("pos"), expectedCount: 3);

    /// <summary>Parsed <c>rot</c> as four doubles (quaternion) when present and well-formed; else null.</summary>
    public double[]? Rotation => TryParseDoubles(GetFirst("rot"), expectedCount: 4);

    /// <summary>
    /// Plan 638: the part's own axis (0 = X, 1 = Y, 2 = Z) its geometry is negated along, from <c>mir</c> (docs/01 §12.6.1: <c>1,1,1</c>, or one component <c>-1</c>), or -1 when
    /// the part is not flipped (no <c>mir</c>, <c>1,1,1</c>, or anything that is not exactly one negative component).
    /// </summary>
    public int MirrorAxis
    {
        get
        {
            var v = TryParseDoubles(GetFirst("mir"), expectedCount: 3);
            if (v is null)
                return -1;
            var axis = -1;
            for (var i = 0; i < 3; i++)
            {
                if (v[i] < 0)
                {
                    if (axis >= 0)
                        return -1;
                    axis = i;
                }
            }
            return axis;
        }
    }

    /// <summary>
    /// The <c>tgt</c> value of this part's <c>PARTDATA</c> child node (docs/01 §12.6.5): the numeric id
    /// suffix of the part a fuel line points at. Null when there is no such node or key.
    /// </summary>
    public string? FuelLineTarget
    {
        get
        {
            foreach (var node in ChildNodes)
            {
                if (!string.Equals(node.Name, "PARTDATA", StringComparison.Ordinal))
                    continue;
                var values = node.GetValues("tgt");
                if (values.Count > 0 && !string.IsNullOrWhiteSpace(values[0]))
                    return values[0].Trim();
            }

            return null;
        }
    }

    /// <summary>
    /// The <c>crossfeedStatus</c> of this part's <c>ModuleToggleCrossfeed</c> module (plan 634): true when fuel flows through the part (a decoupler or pylon with crossfeed
    /// on). Null when the file has no such module or the module says nothing (the part config's default then applies).
    /// </summary>
    public bool? CrossfeedStatus
    {
        get
        {
            foreach (var node in ChildNodes)
            {
                if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                    continue;
                var names = node.GetValues("name");
                if (names.Count == 0 || !string.Equals(names[0].Trim(), "ModuleToggleCrossfeed", StringComparison.Ordinal))
                    continue;
                var values = node.GetValues("crossfeedStatus");
                if (values.Count > 0 && bool.TryParse(values[0].Trim(), out var on))
                    return on;
                return null;
            }

            return null;
        }
    }

    /// <summary>
    /// <c>PARTDATA pos</c>: the point a compound part (fuel line, strut) reaches, three doubles in the part's own
    /// local frame (plan 237, docs/01 §12.6.5). Null when absent or malformed.
    /// </summary>
    public double[]? LinkedMeshPosition => TryParseDoubles(PartDataFirst("pos"), expectedCount: 3);

    /// <summary><c>PARTDATA rot</c>: the target anchor's rotation, four doubles (quaternion xyzw). Null when absent or malformed.</summary>
    public double[]? LinkedMeshRotation => TryParseDoubles(PartDataFirst("rot"), expectedCount: 4);

    /// <summary><c>PARTDATA dir</c>: the line direction, three doubles in the part's local frame. Null when absent or malformed.</summary>
    public double[]? LinkedMeshDirection => TryParseDoubles(PartDataFirst("dir"), expectedCount: 3);

    private string? PartDataFirst(string key)
    {
        foreach (var node in ChildNodes)
        {
            if (!string.Equals(node.Name, "PARTDATA", StringComparison.Ordinal))
                continue;
            var values = node.GetValues(key);
            if (values.Count > 0)
                return values[0];
        }

        return null;
    }

    public IReadOnlyList<string> GetValues(string key)
    {
        var list = new List<string>();
        foreach (var p in Pairs)
        {
            if (string.Equals(p.Key, key, StringComparison.Ordinal))
                list.Add(p.Value);
        }

        return list;
    }

    public string? GetFirst(string key)
    {
        foreach (var p in Pairs)
        {
            if (string.Equals(p.Key, key, StringComparison.Ordinal))
                return p.Value;
        }

        return null;
    }

    /// <summary>
    /// Part name without trailing <c>_&lt;digits&gt;</c> persistent id when the pattern matches
    /// (last underscore followed by one or more digits). Otherwise returns <see cref="PartValue"/> whole.
    /// Heuristic only — not a full stock id parser.
    /// </summary>
    public string GetPartName() => CraftDocument.GetPartName(PartValue);

    private static double[]? TryParseDoubles(string? raw, int expectedCount)
    {
        if (raw is null || raw.Length == 0)
            return null;

        var parts = raw.Split(',');
        if (parts.Length != expectedCount)
        {
            // also allow whitespace-separated
            parts = raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != expectedCount)
                return null;
        }

        var values = new double[expectedCount];
        for (var i = 0; i < expectedCount; i++)
        {
            if (!double.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]))
                return null;
        }

        return values;
    }
}
