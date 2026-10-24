// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Model;

/// <summary>
/// The shader each old-format (<c>.mu</c> version 0 to 3) material index stands for (docs/02 §7.2, plan 400). An old record carries a shader index and a fixed
/// property payload, a newer one the shader's name; both draw with the same compiled shader of the install, so the index resolves to a name and the rest of
/// the loader (the family, the drawing rule) reads old and new records alike. Index 14 does not occur in the stock corpus (plan 629 reads it from a part pack's files, name [H]).
/// <para>
/// Evidence, all from the shipped files (docs/02 §7.2.2): every index's payload properties are declared by the named shader's own property sheet
/// (<c>placedscan shaderprops</c>), and where one surface exists in both forms the values are equal (index 2 <c>navSphere2</c>, 6 <c>Nacelles</c>, 7 <c>CamSat</c>
/// and 12 <c>ProgradeVector</c> and its siblings). Indices 13 and 15 have no such pair; 13 is the weakest reading.
/// </para>
/// </summary>
public static class OldFormatShaders
{
    private static readonly Dictionary<int, string> Names = new()
    {
        [1] = "KSP/Diffuse",
        [2] = "KSP/Specular",
        [3] = "KSP/Bumped",
        [4] = "KSP/Bumped Specular",
        [5] = "KSP/Emissive/Diffuse",
        [6] = "KSP/Emissive/Specular",
        [7] = "KSP/Emissive/Bumped Specular",
        [8] = "KSP/Alpha/Cutoff",
        [9] = "KSP/Alpha/Cutoff Bumped",
        [10] = "KSP/Alpha/Translucent",
        [11] = "KSP/Alpha/Translucent Specular",
        [12] = "KSP/Alpha/Unlit Transparent",
        [13] = "KSP/Unlit",
        [14] = "KSP/Particles/Alpha Blended", // [H] plan 629: not in the stock install; one part pack's rotor-disc models use it with the payload of 15. Only its (transparent) family is used.
        [15] = "KSP/Particles/Additive",
    };

    /// <summary>The indices that have a name.</summary>
    public static IEnumerable<int> Indices => Names.Keys;

    /// <summary>The shader name for an old-format index, or null for an index that does not occur.</summary>
    public static string? NameOf(int index) => Names.TryGetValue(index, out var name) ? name : null;
}
