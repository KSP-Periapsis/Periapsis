// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Crew;

/// <summary>
/// Project-authored crew names (plan 071a): a given name and a family name, each built from our own
/// syllable tables, deterministic for a seed. Deliberately not the original's naming scheme — no shared
/// family name, no borrowed syllables.
/// </summary>
public static class CrewNames
{
    private static readonly string[] Onsets = { "Al", "Bre", "Cor", "Da", "El", "Fen", "Gal", "Hal", "Is", "Jor", "Kai", "Lun", "Mar", "Nev", "Or", "Pell", "Quin", "Ros", "Sel", "Tam", "Ul", "Ves", "Wen", "Yar" };
    private static readonly string[] Codas = { "a", "an", "ek", "en", "ia", "is", "o", "on", "ra", "ric", "un", "y" };
    private static readonly string[] FamilyStarts = { "Ash", "Brook", "Clay", "Dun", "Fair", "Glen", "Hart", "Lark", "Moss", "North", "Rain", "Stone", "Thorn", "West" };
    private static readonly string[] FamilyEnds = { "by", "dale", "field", "ford", "ley", "mere", "ridge", "ton", "well", "wick" };

    /// <summary><paramref name="count"/> distinct names from <paramref name="seed"/>.</summary>
    public static IReadOnlyList<string> Generate(int seed, int count)
    {
        var random = new Random(seed);
        var names = new List<string>(count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var attempts = 0;
        while (names.Count < count && attempts++ < count * 100)
        {
            var given = Onsets[random.Next(Onsets.Length)] + Codas[random.Next(Codas.Length)];
            var family = FamilyStarts[random.Next(FamilyStarts.Length)] + FamilyEnds[random.Next(FamilyEnds.Length)];
            var name = given + " " + family;
            if (seen.Add(name))
                names.Add(name);
        }
        return names;
    }
}
