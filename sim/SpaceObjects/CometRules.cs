// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

namespace Periapsis.Sim.SpaceObjects;

/// <summary>One <c>COMET_ORBIT_TYPE</c> of the install's <c>CometDefs.cfg</c> [C] (docs/41 section 2.3); a test reads the file and compares.</summary>
/// <param name="Name">The type's <c>name</c>: <c>short</c>, <c>intermediate</c>, <c>long</c>, <c>interstellar</c>. It is also the suffix of the type's experiment (<c>cometSample_short</c>...).</param>
/// <param name="Weight"><c>chanceWeight</c>.</param>
/// <param name="Inclination1Min">With <paramref name="Inclination1Max"/>: the range drawn with chance <paramref name="Inclination1Chance"/> (degrees).</param>
/// <param name="Inclination1Max">See <paramref name="Inclination1Min"/>.</param>
/// <param name="Inclination2Min">With <paramref name="Inclination2Max"/>: the other range (the file's key is spelt <c>inclination2MAx</c>).</param>
/// <param name="Inclination2Max">See <paramref name="Inclination2Min"/>.</param>
/// <param name="Inclination1Chance"><c>inclination1Chance</c>.</param>
/// <param name="PeMin">Periapsis as a multiple of the home body's semi-major axis, lowest.</param>
/// <param name="PeMax">Highest.</param>
/// <param name="ApMin">Apoapsis as a multiple of the home body's semi-major axis, lowest (unused when <paramref name="UseEccentricity"/>).</param>
/// <param name="ApMax">Highest.</param>
/// <param name="UseEccentricity">True for the interstellar type: the orbit is drawn by eccentricity (hyperbolic), not by apoapsis.</param>
/// <param name="EccentricityMin"><c>eccentricityMin</c>.</param>
/// <param name="EccentricityMax"><c>eccentricityMax</c>.</param>
/// <param name="MinClass">Smallest size class index (E = 4).</param>
/// <param name="MaxClass">Largest size class index (I = 8).</param>
public readonly record struct CometOrbitType(
    string Name, double Weight,
    double Inclination1Min, double Inclination1Max, double Inclination2Min, double Inclination2Max, double Inclination1Chance,
    double PeMin, double PeMax, double ApMin, double ApMax,
    bool UseEccentricity, double EccentricityMin, double EccentricityMax,
    int MinClass, int MaxClass);

/// <summary>
/// Plan 799 (docs/41 sections 2.2, 2.3, 11): every number the comet feature uses. <b>[C]</b> is a value of the install's <c>CometDefs.cfg</c> (a test compares the file), <b>[P]</b> a reading of a
/// key's comment, <b>[H]</b> our choice where the data is silent. Nothing about a comet is saved anywhere in the install's saves (docs/41 section 3), so the saved form is ours too.
/// </summary>
public static class CometRules
{
    /// <summary>The part every comet vessel carries [C] (docs/41 section 1: the part is the asteroid's with <c>ModuleComet*</c> modules).</summary>
    public const string PartName = "PotatoComet";

    /// <summary>The child node of a comet's <c>VESSEL</c> node that holds what is ours [H] (docs/41 section 11): <c>type</c>, <c>class</c>, <c>seed</c>, <c>radius</c>.</summary>
    public const string NodeName = "COMET";

    /// <summary>The prefix of a comet's vessel name [H] (an asteroid's is <c>Ast. </c>).</summary>
    public const string NamePrefix = "Comet ";

    /// <summary>The four orbit types in the file's order [C].</summary>
    public static readonly CometOrbitType[] OrbitTypes =
    {
        new("short", 50, -15, 15, 165, 180, 0.8, 0.1, 0.31, 0.83, 1.25, false, 0, 0, 4, 5),
        new("intermediate", 40, -40, 40, 40, 180, 0.8, 0.068, 0.31, 1.25, 3.12, false, 0, 0, 5, 7),
        new("long", 9, -40, 40, 40, 180, 0.8, 0.1, 0.31, 4.16, 21, false, 0, 0, 6, 7),
        new("interstellar", 1, -180, 180, -180, 180, 1.0, 0.2, 0.31, 0, 0, true, 1.01, 1.4, 6, 8),
    };

    /// <summary>The orbit type a unit draw (0..1) lands in, by <c>chanceWeight</c> [C].</summary>
    public static CometOrbitType PickType(double unit)
    {
        double total = 0;
        foreach (var t in OrbitTypes)
            total += t.Weight;
        var target = unit * total;
        foreach (var t in OrbitTypes)
        {
            target -= t.Weight;
            if (target < 0)
                return t;
        }
        return OrbitTypes[^1];
    }

    /// <summary>The orbit type of a name, or null.</summary>
    public static CometOrbitType? TypeOf(string? name)
    {
        foreach (var t in OrbitTypes)
            if (string.Equals(t.Name, name, StringComparison.Ordinal))
                return t;
        return null;
    }

    /// <summary>The experiment of a type's sample [C] (docs/41 section 6.3: the suffixes are the type names [P]).</summary>
    public static string SampleExperimentId(string typeName) => "cometSample_" + typeName;

    // ---- COMET_MANAGER: where and how often a comet appears [C] ----

    /// <summary>Nearest a comet first appears to the star, as a multiple of the home body's semi-major axis [C] (<c>minSpawnDistance</c>).</summary>
    public const double SpawnDistanceMin = 1.5;

    /// <summary>Farthest a comet first appears, same unit [C] (<c>maxSpawnDistance</c>).</summary>
    public const double SpawnDistanceMax = 2.5;

    /// <summary>The <c>maxCometsPerUntrackedObjects</c> keys (max untracked objects, comets allowed) [C].</summary>
    private static readonly (double Untracked, double Comets)[] MaxCometsKeys = { (10, 1), (40, 2), (80, 3), (140, 4), (250, 5) };

    /// <summary>
    /// How many comets the universe may hold for a given ceiling of untracked objects [C]: the curve of <c>maxCometsPerUntrackedObjects</c> (linear between its keys, the first key's value below it), floored [H].
    /// The install's ceiling of 10 allows one; each survey telescope (10 more) lifts it to 1 (20), 2 (40).
    /// </summary>
    public static int MaxComets(int maxUntracked)
    {
        if (maxUntracked <= MaxCometsKeys[0].Untracked)
            return (int)MaxCometsKeys[0].Comets;
        for (var i = 1; i < MaxCometsKeys.Length; i++)
        {
            var (x1, y1) = MaxCometsKeys[i];
            if (maxUntracked > x1)
                continue;
            var (x0, y0) = MaxCometsKeys[i - 1];
            return (int)System.Math.Floor(y0 + (y1 - y0) * (maxUntracked - x0) / (x1 - x0) + 1e-9);
        }
        return (int)MaxCometsKeys[^1].Comets;
    }

    /// <summary>
    /// The chance that a spawned object is a comet, given how full the comet allowance is (<paramref name="comets"/> of <paramref name="maxComets"/>) [C]: the <c>spawnChance</c> curve, linear between its keys
    /// (0 to 0.1: 0.1; 0.5: 0.065; 1: 0; the file's tangents are not used) [P].
    /// </summary>
    public static double SpawnChance(int comets, int maxComets)
    {
        if (maxComets <= 0 || comets >= maxComets)
            return 0.0;
        var x = (double)comets / maxComets;
        if (x <= 0.1)
            return 0.1;
        if (x <= 0.5)
            return 0.1 + (0.065 - 0.1) * (x - 0.1) / 0.4;
        return 0.065 * (1.0 - x) / 0.5;
    }

    // ---- classes and radius ----

    /// <summary>The nucleus radius of a class in metres: G is 90 m [C] (the one saved comet request, docs/41 section 2.5); the other classes keep the asteroid classes' proportions [H].</summary>
    public static readonly double[] RadiusMetres = { 0, 0, 0, 0, 25.0, 53.0, 90.0, 122.0, 132.0 };

    /// <summary>The radius of a comet class (E to I) in metres.</summary>
    public static double Radius(int sizeClass) => RadiusMetres[System.Math.Max(4, System.Math.Min(8, sizeClass))];

    /// <summary><c>vesselRangeOrbitLoadOverride</c>: a comet is drawn from this far, metres [C] (a rock's is 100 km, plan 688 [H]).</summary>
    public const double LoadRangeMetres = 150_000.0;

    /// <summary><c>vesselRangeOrbitUnloadOverride</c>: a drawn comet stays drawn out to this, metres [C].</summary>
    public const double UnloadRangeMetres = 151_000.0;

    /// <summary>How far from the controlled vessel an object is drawn: a comet by its own range, with the unload margin once drawn; a rock by <paramref name="rockRange"/>.</summary>
    public static double DrawRange(bool isComet, bool alreadyDrawn, double rockRange) =>
        isComet ? (alreadyDrawn ? UnloadRangeMetres : LoadRangeMetres) : rockRange;

    // ---- COMET_MANAGER: what is drawn [C] ----

    /// <summary><c>minVFXStartDistance</c>: how far from the star (home SMA multiples) a comet's effect starts, lowest [C].</summary>
    public const double VfxStartMin = 1.9;

    /// <summary><c>maxVFXStartDistance</c> [C].</summary>
    public const double VfxStartMax = 2.25;

    /// <summary><c>minComaSizeRatio</c>: coma radius over nucleus radius [C].</summary>
    public const double ComaRatioMin = 300_000.0;

    /// <summary><c>maxComaSizeRatio</c> [C].</summary>
    public const double ComaRatioMax = 1_200_000.0;

    /// <summary><c>minTailLengthRatio</c>: tail length over coma radius [C].</summary>
    public const double TailLengthMin = 45.0;

    /// <summary><c>maxTailLengthRatio</c> [C].</summary>
    public const double TailLengthMax = 105.0;

    /// <summary><c>maxTailWidthRatio</c>: the dust tail's width at the head over the coma's [C].</summary>
    public const double TailWidthRatio = 1.0;

    /// <summary><c>maxIonTailWidthRatio</c>: the ion tail's width at the head over the coma's [C].</summary>
    public const double IonTailWidthRatio = 0.3;

    /// <summary>The <c>comaSizeRatioDistribution</c> and <c>tailLengthRatioDistribution</c> weighting curve [C] ((0,0)(.25,.1)(.5,.5)(.75,.9)(1,1)), linear between its keys [P].</summary>
    public static double SCurve(double u)
    {
        u = System.Math.Max(0.0, System.Math.Min(1.0, u));
        if (u <= 0.25)
            return u / 0.25 * 0.1;
        if (u <= 0.5)
            return 0.1 + (u - 0.25) / 0.25 * 0.4;
        if (u <= 0.75)
            return 0.5 + (u - 0.5) / 0.25 * 0.4;
        return 0.9 + (u - 0.75) / 0.25 * 0.1;
    }

    // ---- fade [C] formulas of the file's comments ----

    /// <summary><c>atmospherePressureForVFXFade</c> in kilopascals [C].</summary>
    public const double FadePressureKPa = 0.05;

    /// <summary><c>gravityAdditionForVFXFadeStart</c> [C].</summary>
    public const double GravityFadeStartAddition = 300.0;

    /// <summary><c>gravityMultiplierForVFXFadeEnd</c> [C].</summary>
    public const double GravityFadeEndMultiplier = 100.0;

    /// <summary><c>gravitySubtractionForVFXFadeEnd</c> [C].</summary>
    public const double GravityFadeEndSubtraction = 20.0;

    /// <summary>Kilopascals in one standard atmosphere.</summary>
    public const double KPaPerAtm = 101.325;
}
