// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.SpaceObjects;

/// <summary>
/// Plan 1453: the ion tail colour of a comet. <c>ionTailColors</c> in the install's <c>CometDefs.cfg</c> is a weighted list of six blues and cyans [C]; one is drawn per comet from its seed
/// by weight [H] (the file says only "weighted list used for randomization"). Red, green, blue of the file's <c>emitterColor</c>; its alpha is for another renderer and is not carried.
/// </summary>
public static class CometIonColors
{
    private static readonly (double R, double G, double B, int Weight)[] Table =
    {
        (0.04313725, 0.2906635, 0.8666667, 25),
        (0.04503382, 0.1821821, 0.8679245, 15),
        (0.1067996, 0.139397, 0.9056604, 15),
        (0.0, 0.5013706, 0.9098039, 10),
        (0.0, 0.5923958, 0.9098039, 5),
        (0.0, 0.7342432, 0.909, 5),
    };

    /// <summary>The number of colours in the list.</summary>
    public static int Count => Table.Length;

    /// <summary>The colour at <paramref name="index"/> and its weight.</summary>
    public static (double R, double G, double B, int Weight) At(int index) => Table[index];

    /// <summary>The index drawn for <paramref name="comet"/>: by weight, from the comet's seed.</summary>
    public static int IndexFor(CometInfo comet)
    {
        var total = 0;
        foreach (var t in Table)
            total += t.Weight;
        var pick = SpaceObjectRules.Unit(comet.Seed, 0x1011C010UL) * total;
        var acc = 0.0;
        for (var i = 0; i < Table.Length; i++)
        {
            acc += Table[i].Weight;
            if (pick < acc)
                return i;
        }
        return Table.Length - 1;
    }

    /// <summary>The ion tail colour of <paramref name="comet"/>.</summary>
    public static (double R, double G, double B) For(CometInfo comet)
    {
        var t = Table[IndexFor(comet)];
        return (t.R, t.G, t.B);
    }
}
