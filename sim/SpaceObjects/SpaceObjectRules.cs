// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

namespace Periapsis.Sim.SpaceObjects;

/// <summary>
/// Plan 688 (docs/41): every number the asteroid feature uses, in one place, each with its source. <b>[C]</b> is a value the install's data states, <b>[P]</b> a reading
/// of saved asteroids (269 of them, docs/41 §3), <b>[H]</b> an owner-design choice of ours where the data is silent (docs/41 §7). A [H] value is changed here and nowhere else.
/// </summary>
public static class SpaceObjectRules
{
    /// <summary>The part every asteroid vessel carries [C] (docs/41 §1).</summary>
    public const string PartName = "PotatoRoid";

    /// <summary>The saved <c>type</c> of an asteroid or comet vessel [C].</summary>
    public const string VesselType = "SpaceObject";

    /// <summary>The saved <c>sit</c> of every one of the 269 saved asteroids [C].</summary>
    public const string Situation = "ORBITING";

    // ---- population: SPACEOBJECTS_LIMITS (Squad/Resources/CometDefs.cfg) [C] ----

    /// <summary>Fewest untracked space objects around the home body [C] (<c>homeBodySpawnGroupMinLimit</c>).</summary>
    public const int HomeMinUntracked = 3;

    /// <summary>Most untracked space objects around the home body [C] (<c>homeBodySpawnGroupMaxLimit</c>).</summary>
    public const int HomeMaxUntracked = 10;

    /// <summary>Plan 790: how many more untracked space objects each active survey telescope allows [C] (<c>perSentinelSpawnGroupMaxLimit</c>, docs/41 section 2.1).</summary>
    public const int PerSurveyTelescopeUntracked = 10;

    /// <summary>Plan 790: how far from a rock's surface a person can take a sample of it, metres [H] (a person's reach; docs/41 section 10).</summary>
    public const double SampleReachMetres = 3.0;

    // ---- orbits of spawned asteroids: docs/41 §3.4, 257 saved star-orbiting asteroids [P] ----

    /// <summary>Semi-major axis as a multiple of the home body's, lowest [P] (0.997 observed).</summary>
    public const double SmaRatioMin = 0.997;

    /// <summary>Semi-major axis as a multiple of the home body's, highest [P] (1.250 observed).</summary>
    public const double SmaRatioMax = 1.25;

    /// <summary>
    /// Plan 1456 (the survey telescope's "passing near a body", <c>#autoLOC_6002285</c>, and the Sentinel texts' "around" a body): whether an object on a heliocentric orbit passes near the orbit of a body whose
    /// semi-major axis about the star is <paramref name="bodySemiMajorAxis"/>. The install gives no distance, so the band is the one the spawner draws a body's group from (<see cref="SmaRatioMin"/> to
    /// <see cref="SmaRatioMax"/> times the body's axis, [P]): the object counts when the distances from the star it sweeps, periapsis to apoapsis (to infinity on an open orbit), meet that band [H].
    /// Every object the spawner makes about the home body passes near it.
    /// </summary>
    public static bool PassesNear(double semiMajorAxis, double eccentricity, double bodySemiMajorAxis)
    {
        if (!(bodySemiMajorAxis > 0.0) || !double.IsFinite(semiMajorAxis) || !double.IsFinite(eccentricity) || semiMajorAxis == 0.0)
            return false;
        double low, high;
        if (eccentricity < 1.0)
        {
            low = semiMajorAxis * (1.0 - eccentricity);
            high = semiMajorAxis * (1.0 + eccentricity);
        }
        else
        {
            low = System.Math.Abs(semiMajorAxis) * (eccentricity - 1.0);
            high = double.PositiveInfinity;
        }
        return low <= SmaRatioMax * bodySemiMajorAxis && high >= SmaRatioMin * bodySemiMajorAxis;
    }

    /// <summary>Eccentricity ceiling [P] (0.200 observed). The draw is squared toward 0 [H]: the median saved value is 0.053, not 0.1.</summary>
    public const double EccentricityMax = 0.2;

    /// <summary>Inclination ceiling in degrees [P] (2.89 observed). The draw is squared toward 0 [H]: the median saved value is 0.79 degrees.</summary>
    public const double InclinationMaxDegrees = 3.0;

    // ---- discovery clock: docs/41 §3.2 ----

    /// <summary><c>DISCOVERY.refTime</c> of every saved asteroid with a finite lifetime [C]: 80 six-hour days.</summary>
    public const double RefTimeSeconds = 1_728_000.0;

    /// <summary>The shortest saved lifetime [C] (98,196 s); a spawned lifetime is drawn between this and <see cref="RefTimeSeconds"/> [P] (all 231 finite lifetimes lie inside).</summary>
    public const double LifetimeMinSeconds = 98_196.0;

    /// <summary>How far ahead of the clock <c>NextSpawnTime</c> was in the 45 saves that carry one [C]: the shortest wait (seconds). A spawn interval is drawn in this band [P].</summary>
    public const double SpawnIntervalMinSeconds = 626.0;

    /// <summary>The longest observed wait to the next spawn [C] (seconds).</summary>
    public const double SpawnIntervalMaxSeconds = 25_626.0;

    // ---- discovery state: docs/41 §3.2, the bit meanings are not in the data [H] ----

    /// <summary><c>DISCOVERY.state</c> of an object nobody tracks [C]: 257 of 269 saved ones, and every one a fresh spawn has.</summary>
    public const int StateUntracked = 1;

    /// <summary><c>DISCOVERY.state</c> of a tracked object [H]: the value the three rendezvous-prepared saved objects carry (bits 0, 2, 3, 4).</summary>
    public const int StateTracked = 29;

    /// <summary>True when a saved <c>state</c> is a tracked object [H]: any bit beyond bit 0 (so 29 and -1, not 1; and 0, the never-observed, is not tracked).</summary>
    public static bool IsTracked(int state) => (state & ~1) != 0;

    // ---- size classes: docs/41 §4 ----

    /// <summary>Number of size classes, <c>TypeA</c>..<c>TypeI</c> [C] (every saved index 0..8 occurs).</summary>
    public const int SizeClassCount = 9;

    /// <summary>
    /// The weight each class is drawn with [P]: how many of the 142 distinct saved asteroids carry it (18, 10, 44, 24, 35, 2, 3, 4, 2). The install's own <c>sizeCurve</c> (docs/41 §2.4)
    /// is a weighting curve of a hidden mapping, so the saved counts are the figures we can verify.
    /// </summary>
    public static readonly double[] SizeWeights = { 18, 10, 44, 24, 35, 2, 3, 4, 2 };

    /// <summary>The class letter: A for 0 to I for 8 [P] (the index-to-letter pairing is not in a file; docs/41 §1.1).</summary>
    public static char Letter(int size) => (char)('A' + Clamp(size));

    /// <summary>The drag-cube label of a size class [P]: <c>TypeA</c>..<c>TypeI</c> (the part's cubes carry exactly these nine labels, docs/41 §1.1). Closes the last item of deployed-drag-cubes.</summary>
    public static string DragCubeLabel(int size) => "Type" + Letter(size);

    /// <summary>
    /// A class's radius in metres [H]. Built from the localised class texts (docs/41 §5: A a few metres, B 4-7 m, C 7-10 m, D 12-18 m, E at least 18 m, F up to 100 m, G up to 200 m
    /// across, H and I up to 250 m across): the middle of each stated range, the top of the open ones. The data gives no radius per class (docs/41 §4).
    /// </summary>
    public static readonly double[] RadiusMetres = { 2.6, 5.5, 8.5, 15.0, 24.0, 50.0, 85.0, 115.0, 125.0 };

    /// <summary>Radius of a class [H].</summary>
    public static double Radius(int size) => RadiusMetres[Clamp(size)];

    // ---- mass: docs/41 §3.3 refutes "density x sphere" as an exact rule [H] ----

    /// <summary><c>ModuleAsteroid.density</c> [C]: 0.03 tonnes per cubic metre.</summary>
    public const double DensityTonnesPerCubicMetre = 0.03;

    /// <summary>Lowest share of the bounding sphere an irregular rock fills [H]. The four loaded saved masses are 0.13 to 0.93 of the sphere of their class's radius here (docs/41 §3.3), so the draw spans 0.10 to 1.0.</summary>
    public const double FillMin = 0.10;

    /// <summary>Highest share of the bounding sphere a rock fills [H].</summary>
    public const double FillMax = 1.0;

    /// <summary>
    /// The mass of a rock in tonnes [H]: <see cref="DensityTonnesPerCubicMetre"/> times the volume of the class's bounding sphere times a fill share the seed decides
    /// (<paramref name="fill01"/> 0..1 maps to <see cref="FillMin"/>..<see cref="FillMax"/>). Two rocks of one class then differ as the saved ones do (class C: 10.5 t and 30.9 t).
    /// </summary>
    public static double MassTonnes(int size, double fill01) => MassTonnesOfRadius(Radius(size), fill01);

    /// <summary>Plan 799: the same rule for a body of a given radius (a comet's nucleus: its density is the asteroid's, docs/41 section 1) [H].</summary>
    public static double MassTonnesOfRadius(double r, double fill01)
    {
        var fill = FillMin + (FillMax - FillMin) * System.Math.Max(0.0, System.Math.Min(1.0, fill01));
        return DensityTonnesPerCubicMetre * (4.0 / 3.0) * System.Math.PI * r * r * r * fill;
    }

    // ---- ore: ModuleAsteroidResource lowRange 80 / highRange 95 [C] ----

    /// <summary>Lowest ore share in percent [C].</summary>
    public const double OreLowPercent = 80.0;

    /// <summary>Highest ore share in percent [C].</summary>
    public const double OreHighPercent = 95.0;

    /// <summary>The non-ore mass of a rock, tonnes [P] (docs/41 §3.3: <c>massThreshold = mass x (1 - displayAbundance)</c> in 3 of the 4 saved rocks); drilling stops when the rock is down to it.</summary>
    public static double ThresholdTonnes(double massTonnes, double oreFraction) => massTonnes * (1.0 - oreFraction);

    /// <summary>
    /// Ore units per second per point of the drill's <c>Efficiency</c>, at the rock's ore share 1 [H] (docs/41 §7 item 7: the rate is not in the data; <c>Q-ast-spawn</c> part C).
    /// The surface drills make <c>Efficiency x abundance</c> units per second (docs/25 §2); the asteroid module has the same key, so the same product is used.
    /// </summary>
    public const double DrillUnitsPerSecondPerEfficiency = 1.0;

    /// <summary>The shipped placeholder part mass an unloaded asteroid keeps [C] (<c>mass = 150</c>, 260 of 269 saved).</summary>
    public const double StubMassTonnes = 150.0;

    /// <summary>The fill share (0..1 for <see cref="MassTonnes"/>) a shape seed gives [H]: the same rock always weighs the same.</summary>
    public static double Fill01(int shapeSeed) => Unit(shapeSeed, 0x51ED2701UL);

    /// <summary>The ore share (0.80..0.95, <c>lowRange</c>..<c>highRange</c> [C]) a shape seed gives a rock that has not been loaded yet [H]: the same rock always reads the same.</summary>
    public static double OreFraction(int shapeSeed) =>
        (OreLowPercent + (OreHighPercent - OreLowPercent) * Unit(shapeSeed, 0xA11CE5UL)) / 100.0;

    /// <summary>A number in [0,1) from a seed and a salt (splitmix64 finaliser): the same on every runtime.</summary>
    public static double Unit(int seed, ulong salt)
    {
        var z = unchecked((ulong)(uint)seed * 0x9E3779B97F4A7C15UL + salt);
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        return (z >> 11) * (1.0 / 9007199254740992.0);
    }

    private static int Clamp(int size) => size < 0 ? 0 : size >= SizeClassCount ? SizeClassCount - 1 : size;
}
