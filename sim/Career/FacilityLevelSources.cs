// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;
using Periapsis.Data.Mods;

namespace Periapsis.Sim.Career;

/// <summary>
/// Plan 1643: a mod that changes the buildings' level prices and limits (a facility-level config node). Given the stock table and prices, it returns
/// its own, or null to leave them as they are. Found in the installed mod assemblies (<see cref="ModPlugins.Assemblies"/>); the core never names the mod.
/// </summary>
public interface IFacilityLevelSource
{
    /// <summary>The changed limits and prices (either null to keep the one given), or null when the database holds nothing for this source.</summary>
    (FacilityLimitsTable? Limits, FacilityPrices? Prices)? Apply(FacilityLimitsTable limits, FacilityPrices prices, ConfigDatabase database, ICollection<string> warnings);
}

/// <summary>Plan 1643: the installed <see cref="IFacilityLevelSource"/>s, found once. With none installed, the stock figures are used unchanged.</summary>
public static class FacilityLevelSources
{
    private static readonly Lazy<IReadOnlyList<IFacilityLevelSource>> Found = new(Discover, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Every installed source, in assembly and type name order.</summary>
    public static IReadOnlyList<IFacilityLevelSource> Installed => Found.Value;

    /// <summary>Runs <paramref name="sources"/> (default: the installed ones) over the stock figures in turn. A source that throws is reported and skipped.</summary>
    public static (FacilityLimitsTable Limits, FacilityPrices Prices) Apply(FacilityLimitsTable limits, FacilityPrices prices, ConfigDatabase? database,
        ICollection<string> warnings, IReadOnlyList<IFacilityLevelSource>? sources = null)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(prices);
        if (database is null)
            return (limits, prices);
        foreach (var source in sources ?? Installed)
        {
            try
            {
                if (source.Apply(limits, prices, database, warnings) is { } changed)
                {
                    limits = changed.Limits ?? limits;
                    prices = changed.Prices ?? prices;
                }
            }
            catch (Exception e) when (e is InvalidOperationException or FormatException or ArgumentException or KeyNotFoundException)
            {
                warnings.Add($"[Periapsis] facility level source {source.GetType().FullName} failed, stock figures kept: {e.Message}");
            }
        }
        return (limits, prices);
    }

    private static IReadOnlyList<IFacilityLevelSource> Discover()
    {
        var sources = new List<IFacilityLevelSource>();
        foreach (var assembly in ModPlugins.Assemblies)
            foreach (var type in assembly.GetTypes().OrderBy(t => t.FullName, StringComparer.Ordinal))
                if (!type.IsAbstract && !type.IsInterface && typeof(IFacilityLevelSource).IsAssignableFrom(type))
                    sources.Add((IFacilityLevelSource)(Activator.CreateInstance(type) ?? throw new InvalidOperationException("Facility level source " + type.FullName + " could not be created.")));
        return sources;
    }
}
