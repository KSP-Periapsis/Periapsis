// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Bodies;

/// <summary>
/// The sub-structures ("mini biomes") of the vehicle assembly building and the spaceplane hangar (plan 443). A tier prefab
/// carries the structures that stand at that level as children of its root, so the structure a collider belongs to follows
/// from the child it sits under, and which structures exist follows from the level: the hex area and main building from
/// level 1; the south complex at level 2 only; the tanks, round tank and pod memorial (assembly building) or tanks, round
/// tank and water tower (hangar) at level 3. The names are the install's own biome display names (the localization
/// dictionary holds each of them as a value); the prefab child names that select them are data literals of the facility
/// prefabs (docs/17 section 8). Which structure each prefab child is [P]: from the owner-approved wiki notes and the child
/// names, not from a stored table. The hangar's level 2 tower is read as part of its main building, since the notes leave the
/// hangar's level 2 unchanged.
/// </summary>
public static class FacilityStructures
{
    /// <summary>The assembly building's hex area (the pad of ground the building stands on): a biome of the install.</summary>
    public const string VabHex = "VAB";

    public const string VabMainBuilding = "VAB Main Building";
    public const string VabSouthComplex = "VAB South Complex";
    public const string VabTanks = "VAB Tanks";
    public const string VabRoundTank = "VAB Round Tank";
    public const string VabPodMemorial = "VAB Pod Memorial";

    /// <summary>The hangar's hex area.</summary>
    public const string SphHex = "SPH";

    public const string SphMainBuilding = "SPH Main Building";
    public const string SphTanks = "SPH Tanks";
    public const string SphRoundTank = "SPH Round Tank";
    public const string SphWaterTower = "SPH Water Tower";

    // (building, structure, first level, last level)
    private static readonly (string Building, string Structure, int From, int To)[] Table =
    {
        (Career.FacilityBuildings.Vab, VabHex, 1, 3),
        (Career.FacilityBuildings.Vab, VabMainBuilding, 1, 3),
        (Career.FacilityBuildings.Vab, VabSouthComplex, 2, 2),
        (Career.FacilityBuildings.Vab, VabTanks, 3, 3),
        (Career.FacilityBuildings.Vab, VabRoundTank, 3, 3),
        (Career.FacilityBuildings.Vab, VabPodMemorial, 3, 3),
        (Career.FacilityBuildings.Sph, SphHex, 1, 3),
        (Career.FacilityBuildings.Sph, SphMainBuilding, 1, 3),
        (Career.FacilityBuildings.Sph, SphTanks, 3, 3),
        (Career.FacilityBuildings.Sph, SphRoundTank, 3, 3),
        (Career.FacilityBuildings.Sph, SphWaterTower, 3, 3),
    };

    /// <summary>Every structure name of both buildings, hex areas first.</summary>
    public static IEnumerable<string> AllNames => Table.Select(t => t.Structure);

    /// <summary>The structures that stand at <paramref name="level"/> of <paramref name="building"/>, in table order (none for another building).</summary>
    public static IReadOnlyList<string> AvailableAt(string building, int level) =>
        Table.Where(t => t.Building == building && level >= t.From && level <= t.To).Select(t => t.Structure).ToList();

    /// <summary>The building a structure name belongs to, or null when the name is not a structure of either.</summary>
    public static string? BuildingOf(string structure)
    {
        foreach (var t in Table)
            if (string.Equals(t.Structure, structure, StringComparison.Ordinal))
                return t.Building;
        return null;
    }

    /// <summary>
    /// True when a touched name may be reported: any name that is not a structure of the two buildings (a pad, a runway, a whole
    /// building), or a structure that stands at the building's current level.
    /// </summary>
    public static bool IsAvailable(string name, Func<string, int> levelOf)
    {
        foreach (var t in Table)
        {
            if (!string.Equals(t.Structure, name, StringComparison.Ordinal))
                continue;
            var level = levelOf(t.Building);
            return level >= t.From && level <= t.To;
        }
        return true;
    }

    /// <summary>
    /// The structure a collider belongs to, from the facility's roster name and the name of the root's child it sits under. Null for a
    /// building that has no structures. A child that names no structure belongs to the hex area (the ground the building stands on).
    /// </summary>
    public static string? StructureOf(string? facilityName, string rootChildName)
    {
        var n = (rootChildName ?? "").Trim().ToLowerInvariant();
        if (facilityName == Career.FacilityBuildings.Vab)
        {
            return n switch
            {
                "vab2" or "vab3" or "mainbuilding" => VabMainBuilding,
                "southcomplex" => VabSouthComplex,
                "tank" => VabTanks,
                "ksp_pad_cyltank" => VabRoundTank,
                "pod memorial" => VabPodMemorial,
                _ => VabHex,
            };
        }
        if (facilityName == Career.FacilityBuildings.Sph)
        {
            return n switch
            {
                "building" or "mainbuilding" or "tower" => SphMainBuilding,
                "tank" => SphTanks,
                "ksp_pad_cyltank" => SphRoundTank,
                "ksp_pad_watertower" => SphWaterTower,
                _ => SphHex,
            };
        }
        return null;
    }
}
