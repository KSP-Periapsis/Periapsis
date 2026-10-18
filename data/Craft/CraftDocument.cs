// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;

namespace Periapsis.Data.Craft;

/// <summary>
/// Minimal <c>.craft</c> document model (docs/01 §12.6): file-scope header pairs + ordered <c>PART</c> list.
/// Structure only — no editor UI, attachment snapping, or flight spawn.
/// </summary>
public sealed class CraftDocument
{
    public const string PartNodeName = "PART";

    public CraftDocument(
        IReadOnlyList<ConfigPair> headerPairs,
        IReadOnlyList<CraftPart> parts)
    {
        HeaderPairs = headerPairs ?? throw new ArgumentNullException(nameof(headerPairs));
        Parts = parts ?? throw new ArgumentNullException(nameof(parts));
    }

    /// <summary>File-scope pairs in document order (unknown keys retained).</summary>
    public IReadOnlyList<ConfigPair> HeaderPairs { get; }

    /// <summary>PART nodes in document order. Empty list if the file has no PART (valid parse).</summary>
    public IReadOnlyList<CraftPart> Parts { get; }

    // --- Common header conveniences (null if absent) ---

    public string? Ship => GetHeader("ship");
    public string? Version => GetHeader("version");
    public string? Type => GetHeader("type");
    public string? Size => GetHeader("size");
    public string? Description => GetHeader("description");

    /// <summary>The craft's flag url (<c>missionFlag</c>, plan 350), or null when the header has none or it is empty (the agency flag then).</summary>
    public string? MissionFlag => GetHeader("missionFlag") is { } flag && flag.Trim().Length > 0 ? flag.Trim() : null;

    public string? GetHeader(string key)
    {
        foreach (var p in HeaderPairs)
        {
            if (string.Equals(p.Key, key, StringComparison.Ordinal))
                return p.Value;
        }

        return null;
    }

    /// <summary>All header values for a key (duplicate keys kept).</summary>
    public IReadOnlyList<string> GetHeaderValues(string key)
    {
        var list = new List<string>();
        foreach (var p in HeaderPairs)
        {
            if (string.Equals(p.Key, key, StringComparison.Ordinal))
                list.Add(p.Value);
        }

        return list;
    }

    /// <summary>
    /// Part name without trailing <c>_&lt;digits&gt;</c> when present, with dots
    /// normalized to underscores. E.g. <c>mk1pod.v2_4292451412</c> → <c>mk1pod_v2</c>.
    /// Stock KSP craft files use dots in part names (<c>mk1pod.v2</c>) while the
    /// PART catalogue uses underscores (<c>mk1pod_v2</c>); this normalization ensures
    /// lookups succeed regardless of convention.
    /// </summary>
    public static string GetPartName(string partValue)
    {
        Guard.ThrowIfNull(partValue);
        var i = partValue.LastIndexOf('_');
        string stripped;
        if (i <= 0 || i == partValue.Length - 1)
        {
            stripped = partValue;
        }
        else
        {
            var allDigits = true;
            for (var c = i + 1; c < partValue.Length; c++)
            {
                if (!char.IsDigit(partValue[c]))
                {
                    allDigits = false;
                    break;
                }
            }
            stripped = allDigits ? partValue[..i] : partValue;
        }

        var name = stripped.Replace('.', '_');
        return DeprecatedPartReplacements.TryGetValue(name, out var replacement) ? replacement : name;
    }

    /// <summary>
    /// Retired parts a craft file may still name, mapped to the live part the reference loads in their place (plan 207)
    /// <c>[P]</c>. Measured, not derived: the data carries no link between them. The retired part stays in the shipped data
    /// (hidden, under a deprecated folder), and folder or name similarity does not predict the mapping. Reference: the
    /// <c>Aeris 4A</c> craft names <c>RCSBlock</c> and loads as four <c>RCSBlock.v2</c> with no <c>RCSBlock</c>
    /// (<c>OBS-2026-10-12-round3-reconstruction</c> §5). Keys and values are byte-matched part names (dots as underscores).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> DeprecatedPartReplacements =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["RCSBlock"] = "RCSBlock_v2",
        };

    /// <summary>
    /// Adjacency: part index → ordered list of <c>link</c> tokens (raw <c>part</c> values of linked parts).
    /// Does not resolve tokens to indices (callers may map via <see cref="PartValue"/>).
    /// </summary>
    public IReadOnlyList<IReadOnlyList<string>> BuildLinkGroups()
    {
        var groups = new List<IReadOnlyList<string>>(Parts.Count);
        foreach (var part in Parts)
            groups.Add(part.Links);
        return groups;
    }

    /// <summary>
    /// Map from part index to indices of linked parts (first matching <see cref="CraftPart.PartValue"/>).
    /// Unresolved link tokens are omitted from the index list (still present in <see cref="BuildLinkGroups"/>).
    /// </summary>
    public IReadOnlyList<IReadOnlyList<int>> BuildLinkAdjacency()
    {
        var byValue = new Dictionary<string, int>(Parts.Count, StringComparer.Ordinal);
        for (var i = 0; i < Parts.Count; i++)
        {
            // First wins if duplicate part values (pathological)
            byValue.TryAdd(Parts[i].PartValue, i);
        }

        var adj = new List<IReadOnlyList<int>>(Parts.Count);
        for (var i = 0; i < Parts.Count; i++)
        {
            var links = Parts[i].Links;
            var indices = new List<int>(links.Count);
            foreach (var token in links)
            {
                if (byValue.TryGetValue(token, out var j))
                    indices.Add(j);
            }

            adj.Add(indices);
        }

        return adj;
    }

    /// <summary>Parse text via <see cref="ConfigParser"/> then map.</summary>
    public static CraftDocument Parse(string text)
    {
        var result = ConfigParser.Parse(text);
        if (!result.Success || result.File is null)
            throw new InvalidOperationException(
                "Config parse failed: " + string.Join("; ", result.Diagnostics.Select(d => d.Message)));
        return Parse(result.File);
    }

    /// <summary>
    /// Map a config tree: all file-scope pairs → header; each top-level <c>PART</c> → parts list.
    /// Non-PART file-scope nodes are ignored (document order of PARTs preserved).
    /// Zero PART nodes → empty <see cref="Parts"/> (no error).
    /// </summary>
    public static CraftDocument Parse(ConfigFile file)
    {
        Guard.ThrowIfNull(file);

        var header = new List<ConfigPair>();
        var parts = new List<CraftPart>();

        foreach (var el in file.Elements)
        {
            switch (el)
            {
                case ConfigPair pair:
                    header.Add(pair);
                    break;
                case ConfigNode node when string.Equals(node.Name, PartNodeName, StringComparison.Ordinal):
                    parts.Add(ParsePart(node));
                    break;
                // Other top-level nodes (rare): skip for craft model
            }
        }

        return new CraftDocument(header, parts);
    }

    /// <summary>Rebuild a <see cref="ConfigFile"/> for emission / round-trip.</summary>
    public ConfigFile ToConfigFile()
    {
        var elements = new List<ConfigElement>(HeaderPairs.Count + Parts.Count);
        elements.AddRange(HeaderPairs);
        foreach (var part in Parts)
            elements.Add(new ConfigNode(PartNodeName, part.Elements));
        return new ConfigFile(elements);
    }

    /// <summary>Write craft text via <see cref="ConfigWriter"/>.</summary>
    public string ToConfigString() => ConfigWriter.WriteToString(ToConfigFile());

    private static CraftPart ParsePart(ConfigNode node)
    {
        var pairs = new List<ConfigPair>();
        var children = new List<ConfigNode>();
        foreach (var el in node.Children)
        {
            switch (el)
            {
                case ConfigPair p:
                    pairs.Add(p);
                    break;
                case ConfigNode n:
                    children.Add(n);
                    break;
            }
        }

        var partVals = node.GetValues("part");
        if (partVals.Count == 0 || string.IsNullOrEmpty(partVals[0]))
            throw new InvalidOperationException("PART node missing required key 'part'.");

        // Snapshot elements so ToConfigFile preserves order
        var elements = node.Children.ToList();
        return new CraftPart(partVals[0], pairs, children, elements);
    }
}
