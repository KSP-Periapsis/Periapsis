// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Geometry;

/// <summary>
/// How one biome dresses the ground (plan 343). On the home body <c>Soil</c> is the ground colour of the biome's grass and sand and the family weights pick
/// between soil, rock and snow; on every other body <c>Soil</c> is a multiplier on that body's own colour-map palette (1 = unchanged).
/// </summary>
/// <param name="Grass">Target share of the grass family (soil, greenery), 0 to 1.</param>
/// <param name="Rock">Target share of the rock family. The slope rule's rock is never taken away: the shader keeps at least the slope's own share.</param>
/// <param name="Sand">Target share of the sand family.</param>
/// <param name="Snow">Target share of the snow family.</param>
/// <param name="Strength">0 leaves the slope and height rules alone, 1 replaces their family weights and soil colour with this biome's (blended across borders by the baked image).</param>
/// <param name="SoilR">Soil colour (home body) or palette multiplier (other bodies), red, linear, 0 to 2.</param>
/// <param name="SoilG">Soil green.</param>
/// <param name="SoilB">Soil blue.</param>
/// <param name="Tone">Brightness multiplier, 0 to 2.</param>
/// <param name="Crater">Multiplier on the body's crater strength, 0 to 2.</param>
/// <param name="Slope">Multiplier on the body's slope darkening, 0 to 2.</param>
public readonly record struct BiomeSurface(
    double Grass, double Rock, double Sand, double Snow, double Strength,
    double SoilR, double SoilG, double SoilB, double Tone, double Crater, double Slope)
{
    /// <summary>A biome the table does not know: the ground is exactly what the slope, height and body rules make of it.</summary>
    public static BiomeSurface Neutral => new(0.25, 0.25, 0.25, 0.25, 0.0, 1.0, 1.0, 1.0, 1.0, 1.0, 1.0);
}

/// <summary>
/// Plan 349: a disc around a place where one biome's ground is dressed as another's. The home body's map calls the whole peninsula under the space centre "Shores" (sand), but the
/// space centre stands on grass; inside <paramref name="InnerMetres"/> every <paramref name="FromBiome"/> texel takes <paramref name="ToBiome"/>'s surface, easing back to its own by
/// <paramref name="OuterMetres"/>. Other biomes (the sea, real beaches beyond the disc) are untouched. Latitude and longitude are in the elevation-map convention the biome map uses.
/// </summary>
public readonly record struct SiteSurfaceOverride(
    int BodyId, double LatitudeDegrees, double ElevationLongitudeDegrees, double BodyRadiusMetres, double InnerMetres, double OuterMetres, string FromBiome, string ToBiome);

/// <summary>
/// The biome-to-surface table (plan 343): one list, chosen by biome <i>name</i> (the stored identifier, case-insensitive), first match wins. The home body has
/// exact names of its own (its biomes are land classes: grass, highlands, shores, ...); every other body is matched by words in the name (lowlands darker with
/// fewer craters, highlands brighter, crater regions with more craters, poles, canyons, ridges), so a name nobody wrote a rule for still gets a sensible look from
/// its words, and a name with no known word stays neutral. The numbers are an original design chosen by eye; none is read from another program.
/// </summary>
public static class BiomeSurfaceRules
{
    /// <summary>Body id of the home body (the one whose ground is built from the four families; every other body keeps its own colour map as the palette).</summary>
    public const int HomeBodyId = 5;

    private enum Match { Exact, Word }

    private sealed record Rule(Match Kind, string Text, int[]? Bodies, BiomeSurface Surface);

    private static BiomeSurface Home(double g, double r, double s, double sn, double k, double sr, double sg, double sb, double tone = 1.0, double slope = 1.0)
        => new(g, r, s, sn, k, sr, sg, sb, tone, 1.0, slope);

    private static BiomeSurface Other(double tone, double crater, double slope, double tr, double tg, double tb, double snow = 0.0)
        => new(snow > 0 ? 1 - snow : 0.34, 0.33, snow > 0 ? 0 : 0.33, snow, 1.0, tr, tg, tb, tone, crater, slope);

    private static readonly int[] HomeOnly = { HomeBodyId };
    private static readonly int[] IcyPoles = { 8, 12, 13, 17 };
    private static readonly int[] DrySea = { 8 };

    private static Rule Word(string word, BiomeSurface surface, int[]? bodies = null) => new(Match.Word, word, bodies, surface);

    // Order matters: the first rule whose text matches wins.
    private static readonly Rule[] Rules =
    {
        // The home body (exact names).
        new(Match.Exact, "Water", HomeOnly, BiomeSurface.Neutral),
        new(Match.Exact, "Grasslands", HomeOnly, Home(0.96, 0.04, 0.0, 0.0, 0.85, 0.0654, 0.0870, 0.004)),
        new(Match.Exact, "Highlands", HomeOnly, Home(0.55, 0.30, 0.15, 0.0, 0.75, 0.165, 0.150, 0.070)),
        new(Match.Exact, "Shores", HomeOnly, Home(0.15, 0.0, 0.85, 0.0, 0.9, 0.420, 0.360, 0.240, 1.05)),
        new(Match.Exact, "Mountains", HomeOnly, Home(0.10, 0.75, 0.0, 0.15, 0.7, 0.190, 0.170, 0.130, 1.0, 1.2)),
        new(Match.Exact, "Deserts", HomeOnly, Home(0.0, 0.05, 0.95, 0.0, 0.92, 0.520, 0.380, 0.200, 1.05)),
        new(Match.Exact, "Badlands", HomeOnly, Home(0.0, 0.45, 0.55, 0.0, 0.88, 0.400, 0.210, 0.100, 0.95, 1.3)),
        new(Match.Exact, "Tundra", HomeOnly, Home(0.50, 0.28, 0.0, 0.22, 0.8, 0.200, 0.200, 0.130, 1.05)),
        new(Match.Exact, "Ice Caps", HomeOnly, Home(0.0, 0.05, 0.0, 0.95, 0.95, 0.800, 0.850, 0.900, 1.1)),
        new(Match.Exact, "Northern Ice Shelf", HomeOnly, Home(0.0, 0.03, 0.0, 0.97, 0.95, 0.800, 0.850, 0.900, 1.1)),
        new(Match.Exact, "Southern Ice Shelf", HomeOnly, Home(0.0, 0.03, 0.0, 0.97, 0.95, 0.800, 0.850, 0.900, 1.1)),

        // Other bodies, by the words of the name. Water first (a bay or a sea has the water's own look, not a land class), then the specific land words.
        new(Match.Exact, "Midland Sea", DrySea, Other(0.84, 0.45, 0.8, 0.98, 0.98, 1.0)),
        Word("sea", BiomeSurface.Neutral),
        Word("lake", BiomeSurface.Neutral),
        Word("bay", BiomeSurface.Neutral),
        Word("shallows", BiomeSurface.Neutral),
        Word("island", Other(1.0, 1.0, 1.0, 1.0, 1.0, 1.0)),
        Word("pole", Other(1.2, 0.6, 0.8, 0.97, 1.0, 1.06, snow: 0.85), IcyPoles),
        Word("poles", Other(1.2, 0.6, 0.8, 0.97, 1.0, 1.06, snow: 0.85), IcyPoles),
        Word("pole", Other(1.1, 1.0, 1.0, 0.97, 1.0, 1.05)),
        Word("poles", Other(1.1, 1.0, 1.0, 0.97, 1.0, 1.05)),
        Word("glacier", Other(1.25, 0.4, 0.8, 0.95, 1.0, 1.08, snow: 0.9)),
        Word("glaciers", Other(1.25, 0.4, 0.8, 0.95, 1.0, 1.08, snow: 0.9)),
        Word("ice", Other(1.2, 0.5, 1.0, 0.95, 1.0, 1.08, snow: 0.8)),
        Word("dunes", Other(1.05, 0.3, 0.7, 1.08, 1.0, 0.88)),
        Word("ejecta", Other(1.18, 0.9, 1.0, 1.02, 1.01, 1.0)),
        Word("sinkhole", Other(0.78, 0.6, 1.6, 0.98, 0.98, 1.0)),
        Word("canyon", Other(0.8, 0.6, 1.6, 1.02, 0.98, 0.95)),
        Word("canyons", Other(0.8, 0.6, 1.6, 1.02, 0.98, 0.95)),
        Word("crater", Other(0.94, 2.2, 1.3, 1.0, 1.0, 1.0)),
        Word("craters", Other(0.94, 2.2, 1.3, 1.0, 1.0, 1.0)),
        Word("peaks", Other(1.1, 0.8, 1.6, 1.0, 1.0, 1.0)),
        Word("ridge", Other(1.08, 0.8, 1.5, 1.0, 1.0, 1.0)),
        Word("ridges", Other(1.08, 0.8, 1.5, 1.0, 1.0, 1.0)),
        Word("mountain", Other(1.1, 0.8, 1.6, 1.0, 1.0, 1.0)),
        Word("mountains", Other(1.1, 0.8, 1.6, 1.0, 1.0, 1.0)),
        Word("range", Other(1.1, 0.8, 1.6, 1.0, 1.0, 1.0)),
        Word("olympus", Other(1.1, 0.8, 1.6, 1.0, 1.0, 1.0)),
        Word("slopes", Other(1.04, 0.9, 1.5, 1.0, 1.0, 1.0)),
        Word("foothills", Other(1.04, 0.9, 1.3, 1.0, 1.0, 1.0)),
        Word("shelf", Other(0.9, 0.5, 0.8, 1.0, 1.0, 1.0)),
        Word("highlands", Other(1.26, 1.3, 1.15, 1.06, 1.03, 0.98)),
        Word("highland", Other(1.26, 1.3, 1.15, 1.06, 1.03, 0.98)),
        Word("lowlands", Other(0.72, 0.35, 0.7, 0.95, 0.97, 1.05)),
        Word("basin", Other(0.72, 0.35, 0.7, 0.95, 0.97, 1.05)),
        Word("flats", Other(0.72, 0.35, 0.7, 0.95, 0.97, 1.05)),
        Word("mara", Other(0.72, 0.35, 0.7, 0.95, 0.97, 1.05)),
        Word("valley", Other(0.85, 0.6, 1.0, 1.0, 1.0, 1.0)),
        Word("valleys", Other(0.85, 0.6, 1.0, 1.0, 1.0, 1.0)),
        Word("fragipan", Other(0.72, 0.35, 0.7, 0.95, 0.97, 1.05)),
        Word("patch", Other(0.72, 0.35, 0.7, 0.95, 0.97, 1.05)),
        Word("midlands", Other(1.0, 1.0, 1.0, 1.0, 1.0, 1.0)),
        Word("midland", Other(1.0, 1.0, 1.0, 1.0, 1.0, 1.0)),
    };

    private static bool HasWord(string name, string word)
    {
        var i = 0;
        while (i < name.Length)
        {
            while (i < name.Length && !char.IsLetterOrDigit(name[i]))
                i++;
            var start = i;
            while (i < name.Length && char.IsLetterOrDigit(name[i]))
                i++;
            if (i > start && name.AsSpan(start, i - start).Equals(word.AsSpan(), StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Plan 349: the space centre's grass. The pad is at geodetic longitude -74.557674 (elevation-map longitude 90 degrees minus that); the map's "Shores" within 4 km of it are grass,
    /// easing back to sand by 9 km. The sea is a different biome and stays as it was, and the beaches beyond the disc stay sand.
    /// </summary>
    public static readonly SiteSurfaceOverride[] SpaceCentreGrass =
    {
        new(HomeBodyId, -0.096910, 90.0 + 74.557674, 600_000.0, 4_000.0, 9_000.0, "Shores", "Grasslands"),
    };

    /// <summary>The overrides of a body (<see cref="SpaceCentreGrass"/> for the home body).</summary>
    public static IReadOnlyList<SiteSurfaceOverride> OverridesFor(int bodyId) => bodyId == HomeBodyId ? SpaceCentreGrass : Array.Empty<SiteSurfaceOverride>();

    /// <summary>The surface of a biome on a body, by name; <see cref="BiomeSurface.Neutral"/> when no rule matches.</summary>
    public static BiomeSurface Find(int bodyId, string biomeName)
    {
        var home = bodyId == HomeBodyId;
        foreach (var rule in Rules)
        {
            var isHomeRule = ReferenceEquals(rule.Bodies, HomeOnly);
            if (isHomeRule != home)
                continue;
            if (rule.Bodies is { } bodies && Array.IndexOf(bodies, bodyId) < 0)
                continue;
            var hit = rule.Kind == Match.Exact
                ? string.Equals(biomeName, rule.Text, StringComparison.OrdinalIgnoreCase)
                : HasWord(biomeName, rule.Text);
            if (hit)
                return rule.Surface;
        }
        return BiomeSurface.Neutral;
    }

    /// <summary>The scale a soil colour is divided by when it is stored in an 8-bit image: 1 on the home body (an absolute colour), 2 elsewhere (a multiplier up to 2).</summary>
    public static double SoilScale(int bodyId) => bodyId == HomeBodyId ? 1.0 : 2.0;
}
