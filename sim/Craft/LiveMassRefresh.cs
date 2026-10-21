// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Plan 232: keeps each assembly part's <see cref="CraftAssemblyPart.MassKg"/> equal to its dry mass plus the current
/// contents of the tanks it owns, so the centre of mass and moment of inertia (both weighted by <c>MassKg</c>) follow
/// the propellant left rather than the launch load.
/// </summary>
public static class LiveMassRefresh
{
    /// <summary>A refresh happens when the summed per-part change exceeds this share of the vessel's mass...</summary>
    public const double RelativeThreshold = 0.001;

    /// <summary>...or this many kilograms, whichever is larger (so a light craft does not refresh on grams).</summary>
    public const double AbsoluteThresholdKg = 1.0;

    /// <summary>
    /// A new part list with refreshed masses, or <c>null</c> when nothing moved past the threshold (the caller keeps
    /// its list, so its reference-keyed caches stay valid). Only parts that own at least one tank and whose catalogue
    /// dry mass is known are touched; tanks with no owner stay where they were counted at spawn.
    /// </summary>
    /// <param name="scratch">Reusable owner-id to contents map; cleared here. Keeps the per-step path allocation-free
    /// when nothing changed.</param>
    public static IReadOnlyList<CraftAssemblyPart>? Refresh(
        IReadOnlyList<CraftAssemblyPart> parts,
        ResourceInventory inventory,
        IReadOnlyDictionary<string, double> dryMassKgByPartName,
        Dictionary<string, double> scratch,
        bool force = false)
    {
        if (parts.Count == 0 || inventory.Tanks.Count == 0)
            return null;

        scratch.Clear();
        var tanks = inventory.Tanks;
        for (var i = 0; i < tanks.Count; i++)
        {
            var owner = tanks[i].OwnerPartInstanceId;
            if (owner is null)
                continue;
            scratch.TryGetValue(owner, out var sum);
            scratch[owner] = sum + tanks[i].ContentsMassKg;
        }
        if (scratch.Count == 0)
            return null;

        double totalMass = 0, change = 0;
        var any = false;
        for (var i = 0; i < parts.Count; i++)
        {
            var p = parts[i];
            totalMass += p.MassKg ?? 0;
            if (!scratch.TryGetValue(p.PartInstanceId, out var contents)
                || !dryMassKgByPartName.TryGetValue(p.PartName, out var dry))
                continue;
            var delta = System.Math.Abs(dry + contents + p.CrewMassKg - (p.MassKg ?? 0));
            if (delta > 1e-9)
            {
                change += delta;
                any = true;
            }
        }
        if (!any)
            return null;
        if (!force && change <= System.Math.Max(AbsoluteThresholdKg, RelativeThreshold * totalMass))
            return null;

        var result = new List<CraftAssemblyPart>(parts.Count);
        for (var i = 0; i < parts.Count; i++)
        {
            var p = parts[i];
            if (scratch.TryGetValue(p.PartInstanceId, out var contents)
                && dryMassKgByPartName.TryGetValue(p.PartName, out var dry))
            {
                var m = dry + contents + p.CrewMassKg; // plan 471: the people seated in the part stay in its mass
                p = p with { MassKg = m > 0 ? m : null };
            }
            result.Add(p);
        }
        PartListLineage.DerivedByMass(result, parts);
        return result;
    }
}
