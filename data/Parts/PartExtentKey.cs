// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Parts;

/// <summary>
/// Plan 514: the key of a part's extent box in the table the ground, the inertia and the collision spheres read. The plain part key holds the box of the default variant; a variant that
/// shows or hides objects has its own box under <c>key#variant</c>.
/// </summary>
public static class PartExtentKey
{
    /// <summary>The key of the box of <paramref name="partKey"/> for a saved variant name (null or empty: the plain key).</summary>
    public static string Of(string partKey, string? variant) =>
        string.IsNullOrWhiteSpace(variant) ? partKey : partKey.Replace('.', '_') + "#" + variant.Trim();

    /// <summary>The box of a part for its variant: the variant's own when the table has one, else the part's plain box.</summary>
    public static bool TryGet(IReadOnlyDictionary<string, DragCube> table, string partKey, string? variant, out DragCube cube)
    {
        if (!string.IsNullOrWhiteSpace(variant) && table.TryGetValue(Of(partKey, variant), out cube!))
            return true;
        return table.TryGetValue(partKey, out cube!);
    }
}
