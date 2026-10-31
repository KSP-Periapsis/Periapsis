// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.SpaceObjects;

/// <summary>
/// Plan 799 (docs/41 section 11): makes a comet from the game's seed and the running spawn count, as <see cref="AsteroidGenerator"/> makes a rock. The orbit type is drawn by the install's
/// <c>chanceWeight</c>s, the periapsis, apoapsis (or eccentricity) and inclination inside that type's ranges, in multiples of the home body's semi-major axis [C]; the class inside the type's class range
/// (uniform [H]); where on the orbit the comet first appears is the install's spawn distance (1.5 to 2.5 times the home distance, on the way in) when the orbit reaches that far, else just inside its apoapsis [H].
/// The comet is an <see cref="AsteroidState"/> with a <see cref="CometInfo"/>, saved as the same <c>VESSEL</c> node plus a <c>COMET</c> child.
/// </summary>
public static class CometGenerator
{
    private const int SaltSeed = 0x0C0E7C0;

    /// <summary>Makes comet number <paramref name="index"/> of a game, found at <paramref name="universalTime"/> on a heliocentric orbit.</summary>
    public static AsteroidState Generate(int gameSeed, int index, double universalTime, int starBodyId, double homeSemiMajorAxis)
    {
        var s = new AsteroidGenerator.Stream(gameSeed ^ SaltSeed, index);
        var type = CometRules.PickType(s.Next());
        var cls = System.Math.Min(type.MaxClass, type.MinClass + (int)(s.Next() * (type.MaxClass - type.MinClass + 1)));
        var perihelion = homeSemiMajorAxis * s.Between(type.PeMin, type.PeMax);
        double sma, ecc;
        if (type.UseEccentricity)
        {
            ecc = s.Between(type.EccentricityMin, type.EccentricityMax);
            sma = perihelion / (1.0 - ecc);
        }
        else
        {
            var aphelion = homeSemiMajorAxis * s.Between(type.ApMin, type.ApMax);
            sma = 0.5 * (perihelion + aphelion);
            ecc = (aphelion - perihelion) / (aphelion + perihelion);
        }

        var inclination = s.Next() < type.Inclination1Chance ? s.Between(type.Inclination1Min, type.Inclination1Max) : s.Between(type.Inclination2Min, type.Inclination2Max);
        var lpe = s.Between(0.0, 360.0);
        var lan = s.Between(0.0, 360.0);
        if (inclination < 0.0)
        {
            inclination = -inclination;
            lan = (lan + 180.0) % 360.0;
        }

        var want = homeSemiMajorAxis * s.Between(CometRules.SpawnDistanceMin, CometRules.SpawnDistanceMax);
        var radius = want;
        if (!type.UseEccentricity)
            radius = System.Math.Min(want, sma * (1.0 + ecc) * 0.98);
        radius = System.Math.Max(radius, perihelion * 1.001);
        var mna = MeanAnomalyInbound(sma, ecc, radius);
        var orbit = OrbitalElements.FromSaveDegrees(sma, ecc, inclination, lpe, lan, mna, universalTime, starBodyId);

        var info = new CometInfo(type.Name, cls, (int)(s.NextBits() >> 33), CometRules.Radius(cls));
        return Build(ref s, orbit, info, universalTime);
    }

    /// <summary>A comet of a chosen type and class on a chosen orbit (a scenario, a test, the harness).</summary>
    public static AsteroidState GenerateAt(int gameSeed, int index, double universalTime, OrbitalElements orbit, string typeName, int sizeClass)
    {
        var type = CometRules.TypeOf(typeName) ?? throw new ArgumentException("not a comet orbit type: " + typeName, nameof(typeName));
        var s = new AsteroidGenerator.Stream(gameSeed ^ SaltSeed, index);
        var cls = System.Math.Max(4, System.Math.Min(8, sizeClass));
        var info = new CometInfo(type.Name, cls, (int)(s.NextBits() >> 33), CometRules.Radius(cls));
        return Build(ref s, orbit, info, universalTime);
    }

    private static AsteroidState Build(ref AsteroidGenerator.Stream s, OrbitalElements orbit, CometInfo info, double universalTime)
    {
        var lifetime = s.Between(SpaceObjectRules.LifetimeMinSeconds, SpaceObjectRules.RefTimeSeconds);
        var name = CometRules.NamePrefix + AsteroidGenerator.NameFrom(ref s)["Ast. ".Length..];
        var pid = AsteroidGenerator.HexId(ref s);
        var persistent = (uint)(s.NextBits() >> 32);
        var partUid = (uint)(s.NextBits() >> 32);
        var node = AsteroidGenerator.BuildNode(name, pid, persistent, partUid, orbit, info.SizeClass, lifetime, universalTime, comet: info);
        if (!AsteroidState.TryFromNode(node, out var state) || state is null)
            throw new InvalidOperationException("The generated comet does not read back.");
        return state;
    }

    /// <summary>
    /// The mean anomaly of the point at distance <paramref name="radius"/> from the star on the way in (true anomaly between -180 and 0 degrees): negative for a hyperbola (before periapsis),
    /// in [0, 2 pi) for an ellipse.
    /// </summary>
    public static double MeanAnomalyInbound(double sma, double ecc, double radius)
    {
        var p = sma * (1.0 - ecc * ecc);
        var cosNu = System.Math.Max(-1.0, System.Math.Min(1.0, (p / radius - 1.0) / ecc));
        var nu = -System.Math.Acos(cosNu);
        if (ecc < 1.0)
        {
            var e = 2.0 * System.Math.Atan2(System.Math.Sqrt(1.0 - ecc) * System.Math.Sin(nu / 2.0), System.Math.Sqrt(1.0 + ecc) * System.Math.Cos(nu / 2.0));
            var m = e - ecc * System.Math.Sin(e);
            return m < 0.0 ? m + 2.0 * System.Math.PI : m;
        }
        var f = 2.0 * Atanh(System.Math.Sqrt((ecc - 1.0) / (ecc + 1.0)) * System.Math.Tan(nu / 2.0));
        return ecc * System.Math.Sinh(f) - f;
    }

    private static double Atanh(double x) => 0.5 * System.Math.Log((1.0 + x) / (1.0 - x));
}
