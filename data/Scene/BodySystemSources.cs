// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;
using Periapsis.Data.Mods;

namespace Periapsis.Data.Scene;

/// <summary>
/// Plan 1641: a mod that changes the planetary system (a planet pack's body configs). It is given the body catalogue text the stock generator wrote
/// (<see cref="StockBodyConfigGenerator"/>, one <c>BODY</c> node per body) and the patched config database, and returns the text with its bodies added or
/// changed, or null to leave it as it is. Found in the installed mod assemblies (<see cref="ModPlugins.Assemblies"/>); the core never names the mod.
/// </summary>
public interface IBodySystemSource
{
    /// <summary>The changed <c>BODY</c> text, or null when the database holds nothing for this source.</summary>
    string? Extend(string bodyConfigText, ConfigDatabase database, ICollection<string> infos, ICollection<string> warnings);

    /// <summary>
    /// Plan 1643: each body's science multipliers and thresholds after the source's changes, given the stock ones (read from the install), or null to
    /// leave them as they are. A body the source adds takes what its config says, else its template's block.
    /// </summary>
    IReadOnlyDictionary<string, Periapsis.Data.Science.BodyScienceValues>? ExtendScience(
        IReadOnlyDictionary<string, Periapsis.Data.Science.BodyScienceValues> stock, ConfigDatabase database, ICollection<string> warnings) => null;

    /// <summary>
    /// Plan 1645: the surfaces of the bodies the source adds or changes (terrain, biome map, colour map, rings), or null for none.
    /// Called once per config database (<see cref="BodySurfaces.ForDatabase"/>); a body left out keeps what the core has for it.
    /// </summary>
    IReadOnlyList<BodySurface>? ExtendSurfaces(ConfigDatabase database, ICollection<string> infos, ICollection<string> warnings) => null;

    /// <summary>
    /// Plan 1646: groups of space objects the source spawns around its bodies (<see cref="SpaceObjectSpawnGroups.ForDatabase"/>), or null for none.
    /// </summary>
    IReadOnlyList<SpaceObjectSpawnGroup>? SpaceObjectGroups(ConfigDatabase database, ICollection<string> warnings) => null;
}

/// <summary>Plan 1641: the installed <see cref="IBodySystemSource"/>s, found once. With none installed, the stock system is used unchanged.</summary>
public static class BodySystemSources
{
    private static readonly Lazy<IReadOnlyList<IBodySystemSource>> Found = new(Discover, LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly object RegisteredGate = new();
    private static readonly List<IBodySystemSource> Registered = new();

    /// <summary>Every installed source, in assembly and type name order, then the ones registered by a native host (<see cref="Register"/>).</summary>
    public static IReadOnlyList<IBodySystemSource> Installed
    {
        get
        {
            lock (RegisteredGate)
                return Registered.Count == 0 ? Found.Value : Found.Value.Concat(Registered).ToList();
        }
    }

    /// <summary>
    /// Plan 1730: a source the native mod host supplies (it runs no mod's DLL for the bodies; it reads the config nodes the mod's loader consumes).
    /// Registered once per process, before the body catalogue is read; the core names no source.
    /// </summary>
    public static void Register(IBodySystemSource source)
    {
        Guard.ThrowIfNull(source);
        lock (RegisteredGate)
            Registered.Add(source);
    }

    /// <summary>Runs every installed source over <paramref name="bodyConfigText"/> in turn. A source that throws is reported and skipped.</summary>
    public static string Apply(string bodyConfigText, ConfigDatabase? database, ICollection<string> infos, ICollection<string> warnings)
    {
        Guard.ThrowIfNull(bodyConfigText);
        if (database is null)
            return bodyConfigText;
        var text = bodyConfigText;
        foreach (var source in Installed)
        {
            try
            {
                if (source.Extend(text, database, infos, warnings) is { } changed)
                    text = changed;
            }
            catch (Exception e) when (e is InvalidOperationException or FormatException or ArgumentException or KeyNotFoundException)
            {
                warnings.Add($"[Periapsis] body system source {source.GetType().FullName} failed, its bodies are left out: {e.Message}");
            }
        }
        return text;
    }

    /// <summary>Plan 1643: runs every installed source's <see cref="IBodySystemSource.ExtendScience"/> over the stock science blocks in turn.</summary>
    public static IReadOnlyDictionary<string, Periapsis.Data.Science.BodyScienceValues> ApplyScience(
        IReadOnlyDictionary<string, Periapsis.Data.Science.BodyScienceValues> stock, ConfigDatabase? database, ICollection<string> warnings)
    {
        Guard.ThrowIfNull(stock);
        if (database is null)
            return stock;
        var science = stock;
        foreach (var source in Installed)
        {
            try
            {
                if (source.ExtendScience(science, database, warnings) is { } changed)
                    science = changed;
            }
            catch (Exception e) when (e is InvalidOperationException or FormatException or ArgumentException or KeyNotFoundException)
            {
                warnings.Add($"[Periapsis] body system source {source.GetType().FullName} science failed, stock values kept: {e.Message}");
            }
        }
        return science;
    }

    private static IReadOnlyList<IBodySystemSource> Discover()
    {
        var sources = new List<IBodySystemSource>();
        foreach (var assembly in ModPlugins.Assemblies)
            foreach (var type in assembly.GetTypes().OrderBy(t => t.FullName, StringComparer.Ordinal))
                if (!type.IsAbstract && !type.IsInterface && typeof(IBodySystemSource).IsAssignableFrom(type))
                    sources.Add((IBodySystemSource)(Activator.CreateInstance(type) ?? throw new InvalidOperationException("Body system source " + type.FullName + " could not be created.")));
        return sources;
    }
}
