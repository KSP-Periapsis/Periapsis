// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Diagnostics.CodeAnalysis;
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
        : this(parts, deprecatedParts, null)
    {
    }

    /// <summary>
    /// <paramref name="b9TankTypes"/> (plan 673) are the <c>B9_TANK_TYPE</c> nodes of the same game data: every part with a <c>ModuleB9PartSwitch</c> is bound to its default subtypes here,
    /// so its mass, cost and resources are the switcher's.
    /// </summary>
    public PartCatalogue(IReadOnlyList<PartDefinition> parts, IReadOnlyCollection<PartDefinition>? deprecatedParts, IReadOnlyDictionary<string, B9TankType>? b9TankTypes)
        : this(parts, deprecatedParts, b9TankTypes, null)
    {
    }

    /// <summary>
    /// <paramref name="unpatchedStockModules"/> (plan 1388) are the module names the stock folders declare before any patch ran
    /// (<see cref="Periapsis.Data.Content.ConfigDatabase.StockModuleNames"/>); null reads them from the stock parts as they are (a catalogue built without a database).
    /// </summary>
    public PartCatalogue(IReadOnlyList<PartDefinition> parts, IReadOnlyCollection<PartDefinition>? deprecatedParts, IReadOnlyDictionary<string, B9TankType>? b9TankTypes, IEnumerable<string>? unpatchedStockModules)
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

        B9TankTypes = b9TankTypes ?? new Dictionary<string, B9TankType>(StringComparer.Ordinal);
        foreach (var p in unique)
            p.BindB9(B9TankTypes);

        // Plan 663: the modules this build leaves inert, per part (the stock parts' module names are the implemented ones).
        var support = ModuleSupport.Build(unique, unpatchedStockModules);
        foreach (var p in unique)
            p.UnsupportedModules = support.UnsupportedOf(p);
        Modules = support;
    }

    /// <summary>Plan 673: the <c>B9_TANK_TYPE</c> nodes the part switchers draw their resources from, by name.</summary>
    public IReadOnlyDictionary<string, B9TankType> B9TankTypes { get; }

    /// <summary>Plan 663: which part modules are implemented and which stay inert (the boot report and a part's notice read it).</summary>
    public ModuleSupport Modules { get; }

    private readonly HashSet<string> _deprecatedKeys;

    /// <summary><see cref="Parts"/> minus definitions read from a <c>zDeprecated</c> tree and minus parts the original never lists (<see cref="PartDefinition.HiddenFromCatalogue"/>, plan 410); the editor picker lists these.</summary>
    public IReadOnlyList<PartDefinition> ListedParts { get; }

    /// <summary>True when the definition <see cref="TryGet"/> resolves for <paramref name="name"/> came from a <c>zDeprecated</c> tree.</summary>
    public bool IsDeprecated(string name) => _deprecatedKeys.Contains(name.Replace('.', '_'));

    public IReadOnlyList<PartDefinition> Parts { get; }
    public IReadOnlyDictionary<string, PartDefinition> ByName { get; }

    public bool TryGet(string name, [NotNullWhen(true)] out PartDefinition? def) => ByName.TryGetValue(name.Replace('.', '_'), out def);

    /// <summary>All named PART nodes in a config file (any depth), document order.</summary>
    public static PartCatalogue FromConfigFile(ConfigFile file)
    {
        Guard.ThrowIfNull(file);
        var list = new List<PartDefinition>();
        Collect(file.Nodes, list, null);
        return new PartCatalogue(list, null, B9PartSwitch.ReadTankTypes(file.Nodes));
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
        if (!Directory.Exists(directory))
            return (new PartCatalogue(new List<PartDefinition>()), new List<PartCatalogueFileError>());
        return FromDatabase(Periapsis.Data.Content.ConfigDatabase.Build(directory, searchOption));
    }

    /// <summary>
    /// Plan 625: the parts of an already-parsed <see cref="Periapsis.Data.Content.ConfigDatabase"/> (every folder of <c>GameData</c>, mods included). Current trees first, deprecated
    /// trees (a <c>zDeprecated</c> folder: superseded part configs for old craft files, resolvable but never listed) after, so a shared name resolves to the current part.
    /// Plan 405: the files are in '/'-normalised path order, so the base tree (Squad/) sorts before an expansion tree (SquadExpansion/) on every platform; compared as written, a
    /// backslash sorts after 'E' and '/' before it, and on Windows the Serenity fragment of the person's part (one science module) won over the real part.
    /// A file that did not parse is isolated into the error list.
    /// </summary>
    public static (PartCatalogue Catalogue, IReadOnlyList<PartCatalogueFileError> Errors) FromDatabase(Periapsis.Data.Content.ConfigDatabase database)
    {
        Guard.ThrowIfNull(database);
        var parts = new List<PartDefinition>();
        var deprecated = new List<PartDefinition>();
        var errors = new List<PartCatalogueFileError>();
        var tankNodes = new List<ConfigNode>();
        var origins = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var ordered = database.Files.Where(f => !f.IsDeprecated).Concat(database.Files.Where(f => f.IsDeprecated));
        foreach (var file in ordered)
        {
            if (!file.Parsed)
            {
                errors.Add(new PartCatalogueFileError(file.AbsolutePath, file.Error ?? "parse failed"));
                continue;
            }
            try
            {
                tankNodes.AddRange(file.File!.Nodes);
                var before = parts.Count;
                Collect(file.File!.Nodes, parts, file.Directory);
                var origin = OriginOf(file, origins); // plan 1471
                for (var i = before; i < parts.Count; i++)
                {
                    parts[i].Origin = origin;
                    if (origin == Periapsis.Data.Content.ModOrigin.StockLabel)
                        parts[i].ModelOrigin = ModelOriginOf(parts[i], file, origins);
                }
                if (file.IsDeprecated)
                    for (var i = before; i < parts.Count; i++)
                        deprecated.Add(parts[i]);
            }
            catch (Exception ex)
            {
                errors.Add(new PartCatalogueFileError(file.AbsolutePath, ex.Message));
            }
        }

        return (new PartCatalogue(parts, deprecated, B9PartSwitch.ReadTankTypes(tankNodes), database.StockModuleNames), errors);
    }

    /// <summary>
    /// Plan 1588: the mod label when a stock-folder part's first <c>MODEL</c> block names a model under a non-stock top-level folder (a mod's patch replaced the model); null otherwise.
    /// The part's own config file stays the origin of the part, so the mod census (plan 1471) is unchanged.
    /// </summary>
    private static string? ModelOriginOf(PartDefinition part, Periapsis.Data.Content.ConfigDbFile file, Dictionary<string, string?> cache)
    {
        var node = part.SourceNode;
        var model = node.Nodes.Where(n => n.Name == "MODEL").Select(n => n.GetValues("model")).FirstOrDefault(v => v.Count > 0)?[0].Trim();
        if (string.IsNullOrEmpty(model) || Periapsis.Data.Content.ModOrigin.FolderOf(model!) is not { } folder || Periapsis.Data.Content.ModFolderReport.IsStockFolder(folder))
            return null;
        var key = "model:" + folder;
        if (!cache.TryGetValue(key, out var label))
        {
            var full = Path.GetFullPath(file.AbsolutePath);
            var gameData = full.Substring(0, Math.Max(0, full.Length - file.RelativePath.Length));
            cache[key] = label = Periapsis.Data.Content.ModOrigin.Label(gameData, folder);
        }
        return label;
    }

    /// <summary>Plan 1471: the origin label of the top-level folder a file sits in (looked up once per folder).</summary>
    private static string? OriginOf(Periapsis.Data.Content.ConfigDbFile file, Dictionary<string, string?> cache)
    {
        var folder = Periapsis.Data.Content.ModOrigin.FolderOf(file.RelativePath);
        if (folder is null)
            return null;
        if (!cache.TryGetValue(folder, out var label))
        {
            var full = Path.GetFullPath(file.AbsolutePath);
            var gameData = full.Substring(0, Math.Max(0, full.Length - file.RelativePath.Length));
            cache[folder] = label = Periapsis.Data.Content.ModOrigin.Label(gameData, folder);
        }
        return label;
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
