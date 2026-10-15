// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>Candidate texture names for one body: the colour map and the normal map, first name found wins.</summary>
/// <param name="Diffuse">Colour map names, in priority order.</param>
/// <param name="Normal">Normal map names, in priority order. Empty for a body without one.</param>
public readonly record struct BodyTextureNameSet(IReadOnlyList<string> Diffuse, IReadOnlyList<string> Normal);

/// <summary>
/// Which scaled-space textures paint each body, by body id. One table for every presentation head (plan 259); it was
/// written once in the Unity renderer and copied into the Godot head. Ids are those of
/// <see cref="StockBodyConfigGenerator.BodyIdByName"/>; names are looked up in <see cref="BodyTextureCatalog"/>.
/// Colour and normal map names come from docs/14 §7.12 (the first two scaled-space textures of each body). The star has no entry: it is
/// drawn unlit with no surface texture. Names are data literals a loader must byte-match from the install.
/// </summary>
public static class BodyTextureNames
{
    private static readonly string[] None = Array.Empty<string>();

    private static readonly IReadOnlyDictionary<int, BodyTextureNameSet> Table = new Dictionary<int, BodyTextureNameSet>
    {
        // Inner planets
        { 2, new(new[] { "moho01" }, new[] { "moho02" }) },
        { 3, new(new[] { "Eve2_00" }, new[] { "Eve2_01" }) },
        { 4, new(new[] { "evemoon100" }, new[] { "evemoon101" }) },
        // Home body system
        { 5, new(new[] { "KerbinScaledSpace300" }, new[] { "KerbinScaledSpace301" }) },
        { 6, new(new[] { "NewMunSurfaceMapDiffuse" }, None) },
        { 7, new(new[] { "NewMunSurfaceMap00" }, new[] { "NormalMap" }) },
        // Outer planets
        { 8, new(new[] { "Duna [Albedo]" }, new[] { "Duna5_01" }) },
        { 9, new(new[] { "desertplanetmoon00" }, None) },
        { 10, new(new[] { "dwarfplanet100" }, new[] { "dwarfplanet101" }) },
        { 11, new(new[] { "CloudPattern_low" }, new[] { "CloudPattern_NRM" }) },
        // Gas giant's moons
        { 12, new(new[] { "newoceanmoon00" }, new[] { "newoceanmoon01" }) },
        { 13, new(new[] { "gp1icemoon00" }, new[] { "gp1icemoon01" }) },
        { 14, new(new[] { "rockyMoon00" }, new[] { "rockyMoon01" }) },
        { 15, new(new[] { "gp1minormoon100" }, new[] { "gp1minormoon101" }) },
        { 16, new(new[] { "gp1minormoon200" }, new[] { "gp1minormoon201" }) },
        { 17, new(new[] { "snowydwarfplanet00" }, new[] { "snowydwarfplanet01" }) },
    };

    /// <summary>Every body id that has texture names, with its names.</summary>
    public static IReadOnlyDictionary<int, BodyTextureNameSet> All => Table;

    /// <summary>The names for a body id; false for the star and for ids the table does not know.</summary>
    public static bool TryGet(int bodyId, out BodyTextureNameSet names) => Table.TryGetValue(bodyId, out names);
}
