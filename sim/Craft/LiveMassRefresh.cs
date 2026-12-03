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
    /// <summary>Plan 1070: the mass of the cradle a part has released (its definition's, by part name), 0 for a part that has not released one.</summary>
    public static double ReleasedKg(in CraftAssemblyPart part, IReadOnlyDictionary<string, double>? cradleKgByPartName) =>
        (part.CradleReleased is true || part.JettisonedObjects is not null) && cradleKgByPartName is not null && cradleKgByPartName.TryGetValue(part.PartName, out var kg) ? kg : 0.0;

    // Plan 1390: a part set to a part switch subtype weighs that subtype's dry mass: the table holds it under the part's bound name, the part name alone is the default subtypes'.
    private static bool TryDry(IReadOnlyDictionary<string, double> table, in CraftAssemblyPart part, out double dry) =>
        table.TryGetValue(part.BoundName, out dry) || table.TryGetValue(part.PartName, out dry);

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
        bool force = false,
        IReadOnlyDictionary<string, double>? cradleKgByPartName = null)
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
                || !TryDry(dryMassKgByPartName, p, out var dry))
                continue;
            dry -= ReleasedKg(p, cradleKgByPartName);
            var delta = System.Math.Abs(dry + contents + p.CrewMassKg + p.ExternalMassKg - (p.MassKg ?? 0));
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
                && TryDry(dryMassKgByPartName, p, out var dry))
            {
                var m = dry - ReleasedKg(p, cradleKgByPartName) + contents + p.CrewMassKg + p.ExternalMassKg; // plan 471: the people seated in the part stay in its mass; plan 1070: a released cradle is gone from it
                p = p with { MassKg = m > 0 ? m : null };
            }
            result.Add(p);
        }
        PartListLineage.DerivedByMass(result, parts);
        return result;
    }
}
