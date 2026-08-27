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
/// </summary>
public sealed class PartCatalogue
{
    public PartCatalogue(IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);
        var map = new Dictionary<string, PartDefinition>(StringComparer.Ordinal);
        var unique = new List<PartDefinition>();
        foreach (var p in parts)
        {
            // Normalize dots → underscores so that both underscore-style names
            // (mk1pod_v2) and dot-style names (mk1pod.v2) resolve to the
            // same key. CraftDocument.GetPartName also normalizes.
            var key = p.Name.Replace('.', '_');
            if (map.TryAdd(key, p))
                unique.Add(p);
        }

        Parts = unique;
        ByName = map;
    }

    public IReadOnlyList<PartDefinition> Parts { get; }
    public IReadOnlyDictionary<string, PartDefinition> ByName { get; }

    public bool TryGet(string name, out PartDefinition? def) => ByName.TryGetValue(name.Replace('.', '_'), out def);

    /// <summary>All named PART nodes in a config file (any depth), document order.</summary>
    public static PartCatalogue FromConfigFile(ConfigFile file)
    {
        Guard.ThrowIfNull(file);
        var list = new List<PartDefinition>();
        Collect(file.Nodes, list);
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
        var errors = new List<PartCatalogueFileError>();

        if (!Directory.Exists(directory))
            return (new PartCatalogue(parts), errors);

        foreach (var path in Directory.EnumerateFiles(directory, "*.cfg", searchOption)
                     .OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            if (IsDeprecatedCfgPath(path))
                continue;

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

                Collect(result.File.Nodes, parts);
            }
            catch (Exception ex)
            {
                errors.Add(new PartCatalogueFileError(path, ex.Message));
            }
        }

        return (new PartCatalogue(parts), errors);
    }

    /// <summary>
    /// True when <paramref name="path"/> walks through a <c>zDeprecated</c> directory.
    /// Those trees keep superseded part configs for old craft files; they must not
    /// appear as placeable catalogue rows.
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

    private static void Collect(IEnumerable<ConfigNode> nodes, List<PartDefinition> list)
    {
        foreach (var n in nodes)
        {
            if (PartDefinition.TryParse(n, out var def) && def is not null)
                list.Add(def);
            Collect(n.Nodes, list);
        }
    }
}

/// <summary>Isolated cfg error during directory catalogue walk.</summary>
public readonly record struct PartCatalogueFileError(string Path, string Message);
