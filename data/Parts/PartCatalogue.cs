// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// Catalogue of <see cref="PartDefinition"/> keyed by part <c>name</c> (type id).
/// First definition wins on duplicate names (document order) — <see cref="Parts"/>
/// and <see cref="ByName"/> agree. A stock install ships current parts under
/// <c>Squad/Parts</c> and superseded copies of the same type id under
/// <c>Squad/zDeprecated</c> (old <c>mesh = model.mu</c> / <c>scale = 0.1</c>
/// node coordinates). Listing both made the editor catalogue show two identical
/// rows (e.g. <c>fuelTank_long</c>, <c>fuelTankSmall</c>) whose second copy
/// never snapped, because placement uses that definition's nodes against the
/// current mesh.
/// <para>
/// Plan 081: stock craft files still name parts that exist only under
/// <c>zDeprecated</c>, so <see cref="FromDirectory"/> reads those trees <b>last</b>
/// (a current part always wins a shared name) and keeps their definitions
/// resolvable through <see cref="TryGet"/>, <see cref="ByName"/> and
/// <see cref="Parts"/>. They are never listed: <see cref="ListedParts"/> leaves them
/// out, so the editor picker shows no duplicate rows. Deprecated parts appear only
/// by loading a craft that names them.
/// </para>
/// </summary>
public sealed class PartCatalogue
{
    public PartCatalogue(IReadOnlyList<PartDefinition> parts)
        : this(parts, null)
    {
    }

    /// <summary>
    /// <paramref name="deprecatedParts"/> are the definitions (by reference) that came from a
    /// <c>zDeprecated</c> tree; they resolve like any other but are excluded from <see cref="ListedParts"/>.
    /// </summary>
    public PartCatalogue(IReadOnlyList<PartDefinition> parts, IReadOnlyCollection<PartDefinition>? deprecatedParts)
    {
        Guard.ThrowIfNull(parts);
        var deprecatedSet = new HashSet<PartDefinition>();
        if (deprecatedParts is not null)
            foreach (var d in deprecatedParts)
                deprecatedSet.Add(d);
        var listed = new List<PartDefinition>();
        var deprecatedKeys = new HashSet<string>(StringComparer.Ordinal);
        var map = new Dictionary<string, PartDefinition>(StringComparer.Ordinal);
        var unique = new List<PartDefinition>();
        foreach (var p in parts)
        {
            // Normalize dots → underscores so that both underscore-style names
            // (mk1pod_v2) and dot-style names (mk1pod.v2) resolve to the
            // same key. CraftDocument.GetPartName also normalizes.
            var key = p.Name.Replace('.', '_');
            if (map.TryAdd(key, p))
            {
                unique.Add(p);
                if (deprecatedSet.Contains(p))
                    deprecatedKeys.Add(key);
                else if (!p.HiddenFromCatalogue)
                    listed.Add(p);
            }
        }

        Parts = unique;
        ListedParts = listed;
        ByName = map;
        _deprecatedKeys = deprecatedKeys;
    }

    private readonly HashSet<string> _deprecatedKeys;

    /// <summary><see cref="Parts"/> minus definitions read from a <c>zDeprecated</c> tree and minus parts the original never lists (<see cref="PartDefinition.HiddenFromCatalogue"/>, plan 410); the editor picker lists these.</summary>
    public IReadOnlyList<PartDefinition> ListedParts { get; }

    /// <summary>True when the definition <see cref="TryGet"/> resolves for <paramref name="name"/> came from a <c>zDeprecated</c> tree.</summary>
    public bool IsDeprecated(string name) => _deprecatedKeys.Contains(name.Replace('.', '_'));

    public IReadOnlyList<PartDefinition> Parts { get; }
    public IReadOnlyDictionary<string, PartDefinition> ByName { get; }

    public bool TryGet(string name, out PartDefinition? def) => ByName.TryGetValue(name.Replace('.', '_'), out def);

    /// <summary>All named PART nodes in a config file (any depth), document order.</summary>
    public static PartCatalogue FromConfigFile(ConfigFile file)
    {
        Guard.ThrowIfNull(file);
        var list = new List<PartDefinition>();
        Collect(file.Nodes, list, null);
        return new PartCatalogue(list);
    }

    /// <summary>Parse config text and collect PART definitions. Skips PART nodes without <c>name</c>.</summary>
    public static PartCatalogue FromText(string configText)
    {
        var result = ConfigParser.Parse(configText);
        if (!result.Success || result.File is null)
            throw new InvalidOperationException(
                "Config parse failed: " + string.Join("; ", result.Diagnostics.Select(d => d.Message)));
        return FromConfigFile(result.File);
    }

    /// <summary>
    /// Best-effort walk of <c>*.cfg</c> under a directory. Isolates per-file errors:
    /// a bad cfg does not abort the walk. Returns catalogue + file error list.
    /// </summary>
    public static (PartCatalogue Catalogue, IReadOnlyList<PartCatalogueFileError> Errors) FromDirectory(
        string directory,
        SearchOption searchOption = SearchOption.AllDirectories)
    {
        Guard.ThrowIfNull(directory);
        var parts = new List<PartDefinition>();
        var deprecated = new List<PartDefinition>();
        var errors = new List<PartCatalogueFileError>();

        if (!Directory.Exists(directory))
            return (new PartCatalogue(parts), errors);

        // Current trees first, deprecated trees after, so a shared name resolves to the current part.
        // Plan 405: ordered with '/' for every separator, so the base tree (Squad/) sorts before an expansion tree (SquadExpansion/) on every platform. Compared as
        // written, a backslash sorts after 'E' and '/' before it: on Windows the Serenity fragment of the person's part (one science module) won over the real part.
        var ordered = Directory.EnumerateFiles(directory, "*.cfg", searchOption)
            .OrderBy(p => p.Replace(Path.DirectorySeparatorChar, '/').Replace(Path.AltDirectorySeparatorChar, '/'), StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var path in ordered.Where(p => !IsDeprecatedCfgPath(p)).Concat(ordered.Where(IsDeprecatedCfgPath)))
        {
            var isDeprecated = IsDeprecatedCfgPath(path);
            try
            {
                var result = ConfigParser.ParseFile(path);
                if (!result.Success || result.File is null)
                {
                    var msg = result.Diagnostics.Count > 0
                        ? string.Join(" | ", result.Diagnostics.Select(d => d.ToString()))
                        : "parse failed";
                    errors.Add(new PartCatalogueFileError(path, msg));
                    continue;
                }

                var before = parts.Count;
                Collect(result.File.Nodes, parts, Path.GetDirectoryName(Path.GetFullPath(path)));
                if (isDeprecated)
                    for (var i = before; i < parts.Count; i++)
                        deprecated.Add(parts[i]);
            }
            catch (Exception ex)
            {
                errors.Add(new PartCatalogueFileError(path, ex.Message));
            }
        }

        return (new PartCatalogue(parts, deprecated), errors);
    }

    /// <summary>
    /// True when <paramref name="path"/> walks through a <c>zDeprecated</c> directory.
    /// Those trees keep superseded part configs for old craft files; they resolve for
    /// craft loading but must not appear as placeable catalogue rows.
    /// </summary>
    private static bool IsDeprecatedCfgPath(string path)
    {
        var segments = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        foreach (var segment in segments)
        {
            if (string.Equals(segment, "zDeprecated", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static void Collect(IEnumerable<ConfigNode> nodes, List<PartDefinition> list, string? configDirectory)
    {
        foreach (var n in nodes)
        {
            if (PartDefinition.TryParse(n, out var def) && def is not null)
            {
                // Plan 148: remember which directory declared the part, for legacy `mesh =` resolution.
                def.ConfigDirectory = configDirectory;
                list.Add(def);
            }
            Collect(n.Nodes, list, configDirectory);
        }
    }
}

/// <summary>Isolated cfg error during directory catalogue walk.</summary>
public readonly record struct PartCatalogueFileError(string Path, string Message);
