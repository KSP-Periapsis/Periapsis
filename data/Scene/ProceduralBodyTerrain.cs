// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;

namespace Periapsis.Data.Scene;

/// <summary>
/// Plan 347: the elevation of a body that has no stored height map (ids 4, 7, 9, 15, 16), built from the
/// procedural surface modifiers the install attaches to the body's terrain root (<c>docs/14</c> §7.23).
/// <para>
/// <b>What is decoded and what is not.</b> Each modifier's <i>parameters</i> are read from the bytes
/// (<c>[C]</c> for the byte layouts, see <see cref="ProceduralTerrainReader"/>): the seed, the amplitude in
/// metres, the octave count, the persistence, the frequency and, on one family, the lacunarity; the order the
/// modifiers run in; one constant vertical offset. The install holds <b>no noise function</b>: the lattice and
/// the hash that turn a seed into a field are code, not data. So the noise below is this project's own
/// value-noise fBm driven by those parameters (<c>[H]</c>): the same amplitudes, octave counts, persistences
/// and frequencies, the same seeds, the same addition order, but not the same field. A hill is where the
/// stored amplitude says one may be, not where the original has it. The mapping of each noise onto
/// <c>[0, 1]</c> (heights are never below the datum from the noise terms) is also <c>[H]</c>.
/// </para>
/// </summary>
public sealed class ProceduralBodyTerrain
{
    /// <summary>Changing any constant in this file must change this, so terrain caches rebuild.</summary>
    public const int Version = 2;

    /// <summary>
    /// How far a noise value (about ±0.6 for the fBm below) is stretched so that a term's top reaches about its
    /// stated amplitude on the highest ground: unit = clamp(0.5 + 0.5 · spread · noise, 0, 1). Calibrated in
    /// <c>ProceduralBodyTerrainTests</c> (the 99.9th percentile of a term over the sphere is above 0.95).
    /// </summary>
    public const double NoiseSpread = 1.10;

    private readonly ProceduralHeightTerm[] _terms;

    public ProceduralBodyTerrain(int bodyId, IReadOnlyList<ProceduralHeightTerm> terms)
    {
        BodyId = bodyId;
        var sorted = new List<ProceduralHeightTerm>(terms);
        sorted.Sort((a, b) => a.Order.CompareTo(b.Order)); // stable enough: orders are distinct per body in the install
        _terms = sorted.ToArray();
    }

    public int BodyId { get; }

    /// <summary>The terms in the order they are added (ascending stored order).</summary>
    public IReadOnlyList<ProceduralHeightTerm> Terms => _terms;

    /// <summary>Elevation above the body's nominal radius, in metres, at a body-fixed latitude and longitude.</summary>
    public double ElevationMetres(double latitudeRadians, double longitudeRadians)
    {
        var cl = Math.Cos(latitudeRadians);
        var x = cl * Math.Cos(longitudeRadians);
        var y = cl * Math.Sin(longitudeRadians);
        var z = Math.Sin(latitudeRadians);
        double total = 0;
        for (int i = 0; i < _terms.Length; i++)
            total += _terms[i].Metres(x, y, z);
        return total;
    }

    private double? _mean;

    /// <summary>
    /// Mean elevation over the sphere (a fixed 4,096-point spiral, so it is deterministic): where the typical ground is relative to the
    /// nominal radius. A head sizes the far-away globe by it so the globe and the terrain agree in size.
    /// </summary>
    public double MeanMetres()
    {
        if (_mean is double cached)
            return cached;
        const int n = 4096;
        double sum = 0;
        for (int i = 0; i < n; i++)
        {
            var z = 1.0 - 2.0 * (i + 0.5) / n;
            var r = Math.Sqrt(1.0 - z * z);
            var phi = i * 2.399963229728653; // golden angle
            double total = 0;
            for (int k = 0; k < _terms.Length; k++)
                total += _terms[k].Metres(r * Math.Cos(phi), r * Math.Sin(phi), z);
            sum += total;
        }
        _mean = sum / n;
        return _mean.Value;
    }

    /// <summary>Largest value the sum can reach (every noise term at its top): the "maximum relief" bound.</summary>
    public double MaximumPossibleMetres()
    {
        double total = 0;
        foreach (var t in _terms)
            total += t.MaximumMetres;
        return total;
    }

    /// <summary>Bytes identifying everything <see cref="ElevationMetres"/> reads, for terrain cache keys.</summary>
    public void WriteFingerprint(BinaryWriter w)
    {
        w.Write(Version);
        w.Write(BodyId);
        w.Write(_terms.Length);
        foreach (var t in _terms)
        {
            w.Write(t.GetType().Name);
            w.Write(t.Order);
            t.WriteFingerprint(w);
        }
    }
}

/// <summary>One modifier of <see cref="ProceduralBodyTerrain"/>.</summary>
public abstract class ProceduralHeightTerm
{
    protected ProceduralHeightTerm(int order) => Order = order;

    /// <summary>The stored order key (<c>docs/14</c> §7.14.1 +20); terms are added in ascending order.</summary>
    public int Order { get; }

    /// <summary>Contribution in metres at a unit direction.</summary>
    public abstract double Metres(double x, double y, double z);

    /// <summary>Largest contribution this term can make.</summary>
    public abstract double MaximumMetres { get; }

    public abstract void WriteFingerprint(BinaryWriter w);
}

/// <summary>
/// The modifier family with <c>[int seed][double amplitude][double octaves][double persistence][double frequency]</c>
/// (five of the install's fifteen instances of two scriptIds; <c>docs/14</c> §7.23.2). Lacunarity is not stored;
/// 2 is used (<c>[H]</c>).
/// </summary>
public sealed class RollingNoiseTerm : ProceduralHeightTerm
{
    public const double DefaultLacunarity = 2.0;

    public RollingNoiseTerm(int order, int seed, double amplitudeMetres, double octaves, double persistence, double frequency)
        : base(order)
    {
        Seed = seed; AmplitudeMetres = amplitudeMetres; Octaves = octaves; Persistence = persistence; Frequency = frequency;
    }

    public int Seed { get; }
    public double AmplitudeMetres { get; }
    public double Octaves { get; }
    public double Persistence { get; }
    public double Frequency { get; }

    public override double MaximumMetres => AmplitudeMetres;

    public override double Metres(double x, double y, double z) =>
        AmplitudeMetres * ProceduralNoise.Unit(ProceduralNoise.Fbm(x, y, z, Frequency, (int)Math.Round(Octaves), Persistence, DefaultLacunarity, Seed));

    public override void WriteFingerprint(BinaryWriter w)
    {
        w.Write(Seed); w.Write(AmplitudeMetres); w.Write(Octaves); w.Write(Persistence); w.Write(Frequency);
    }
}

/// <summary>
/// The modifier family with <c>[float amplitude][int seed][float frequency][float lacunarity][float persistence][int octaves]</c>
/// (eight instances; <c>docs/14</c> §7.23.3). The field roles are <c>[P]</c> from the value ranges.
/// </summary>
public sealed class OctaveNoiseTerm : ProceduralHeightTerm
{
    public OctaveNoiseTerm(int order, int seed, double amplitudeMetres, int octaves, double persistence, double lacunarity, double frequency)
        : base(order)
    {
        Seed = seed; AmplitudeMetres = amplitudeMetres; Octaves = octaves; Persistence = persistence; Lacunarity = lacunarity; Frequency = frequency;
    }

    public int Seed { get; }
    public double AmplitudeMetres { get; }
    public int Octaves { get; }
    public double Persistence { get; }
    public double Lacunarity { get; }
    public double Frequency { get; }

    public override double MaximumMetres => AmplitudeMetres;

    public override double Metres(double x, double y, double z) =>
        AmplitudeMetres * ProceduralNoise.Unit(ProceduralNoise.Fbm(x, y, z, Frequency, Octaves, Persistence, Lacunarity, Seed));

    public override void WriteFingerprint(BinaryWriter w)
    {
        w.Write(Seed); w.Write(AmplitudeMetres); w.Write(Octaves); w.Write(Persistence); w.Write(Lacunarity); w.Write(Frequency);
    }
}

/// <summary>A constant vertical offset in metres (the one-double modifier, <c>docs/14</c> §7.23.4).</summary>
public sealed class OffsetTerm : ProceduralHeightTerm
{
    public OffsetTerm(int order, double metres) : base(order) => OffsetMetres = metres;

    public double OffsetMetres { get; }

    public override double MaximumMetres => OffsetMetres;

    public override double Metres(double x, double y, double z) => OffsetMetres;

    public override void WriteFingerprint(BinaryWriter w) => w.Write(OffsetMetres);
}

/// <summary>
/// The single-instance planet modifier of the small moon (id 7; <c>docs/14</c> §7.23.5): a seed, a 5,000 m
/// amplitude, noise parameters and a table of four altitude bands. The byte layout is <c>[C]</c>; how the
/// parameters combine is not in the data, so the shape below is this project's <c>[H]</c>: a broad fBm that
/// is pinned to the datum over its low part (the lowest band's stored altitude range is 0.001 of the
/// amplitude, so a wide level floor is implied), a ruggedness fBm that scales the high ground, and fine
/// detail. Frequencies and persistences are the stored ones; <see cref="NormalisedPeakFraction"/> bounds the
/// top (the highest band's stored range ends at 2.0 of the amplitude, far above any peak).
/// </summary>
public sealed class PlanetNoiseTerm : ProceduralHeightTerm
{
    /// <summary>Highest ground as a fraction of the amplitude (project choice, <c>[H]</c>).</summary>
    public const double NormalisedPeakFraction = 1.15;

    /// <summary>The fraction of the broad field's range that stays on the floor (project choice, <c>[H]</c>).</summary>
    public const double FloorFraction = 0.38;

    /// <summary>The broad field's value that reaches the full amplitude (its practical top; project choice, <c>[H]</c>).</summary>
    public const double TopFraction = 0.80;

    /// <summary>The broad field is sampled at this fraction of the stored frequency, so the hills are wider (project choice, <c>[H]</c>).</summary>
    public const double BroadFrequencyScale = 0.7;

    /// <summary>Exponent on the height above the floor: below 1 of the range the ground stays low and flat, summits stay (project choice, <c>[H]</c>).</summary>
    public const double HeightExponent = 1.5;

    /// <summary>The stored lowest band's altitude range as a fraction of the amplitude ([0, 0.001], <c>docs/14</c> 7.23.4, <c>[P]</c>): ground that would rise less than this is clamped to the datum, so the floor is exactly level (plan 349).</summary>
    public const double FloorBandFraction = 0.001;

    /// <summary>
    /// How far (in units of the broad field's rise above the floor, 0 to 1) the slopes take to come up to their full steepness after the level floor: the rise is eased in over this width
    /// with a smoothstep, so a flat meets its slopes within about two kilometres instead of creeping up for tens (plan 349, project choice, <c>[H]</c>).
    /// </summary>
    public const double SlopeEaseWidth = 0.12;

    public PlanetNoiseTerm(
        int order, int seed, double amplitudeMetres,
        double broadFrequency, double broadPersistence,
        double ruggedFrequency, double ruggedPersistence,
        double detailFrequency, double detailPersistence)
        : base(order)
    {
        Seed = seed; AmplitudeMetres = amplitudeMetres;
        BroadFrequency = broadFrequency; BroadPersistence = broadPersistence;
        RuggedFrequency = ruggedFrequency; RuggedPersistence = ruggedPersistence;
        DetailFrequency = detailFrequency; DetailPersistence = detailPersistence;
    }

    public int Seed { get; }
    public double AmplitudeMetres { get; }
    public double BroadFrequency { get; }
    public double BroadPersistence { get; }
    public double RuggedFrequency { get; }
    public double RuggedPersistence { get; }
    public double DetailFrequency { get; }
    public double DetailPersistence { get; }

    public override double MaximumMetres => AmplitudeMetres * NormalisedPeakFraction;

    /// <summary>
    /// Plan 1564: the ruggedness field of this term (the one made from the stored frequency and persistence at +124/+100, 0 to 1) at a unit direction, for what needs the stored term's own variation without its height
    /// (the steepness of the flats' sides, <see cref="FlatsEdgeProfile"/>). The field's shape is this project's <c>[H]</c> like the rest of the noise.
    /// </summary>
    public double RuggednessUnit(double x, double y, double z) =>
        ProceduralNoise.Unit(ProceduralNoise.Fbm(x, y, z, RuggedFrequency, 5, RuggedPersistence, 2.0, Seed + 17));

    public override double Metres(double x, double y, double z)
    {
        var broad = ProceduralNoise.Unit(ProceduralNoise.Fbm(x, y, z, BroadFrequency * BroadFrequencyScale, 5, BroadPersistence, 2.0, Seed));
        // Pinned to the datum below FloorFraction; rises over the rest of the range.
        var above = (broad - FloorFraction) / (TopFraction - FloorFraction);
        if (above <= 0)
            return 0.0;
        var ease = Math.Min(above / SlopeEaseWidth, 1.0);
        ease = ease * ease * (3.0 - 2.0 * ease);
        above = Math.Pow(above, HeightExponent) * ease;
        var rugged = ProceduralNoise.Unit(ProceduralNoise.Fbm(x, y, z, RuggedFrequency, 5, RuggedPersistence, 2.0, Seed + 17));
        var detail = ProceduralNoise.Fbm(x, y, z, DetailFrequency, 4, DetailPersistence, 2.0, Seed + 31);
        // High ground is craggier than low ground: ruggedness and detail grow with the height.
        var shape = above * (0.80 + 0.40 * rugged) + 0.02 * above * detail;
        // The stored lowest band is 0.001 of the amplitude wide: ground inside it is the level floor (exactly 0), the rest rises from it without a step.
        shape -= FloorBandFraction;
        if (shape <= 0) return 0.0;
        // Above 0.9 of the amplitude the top is compressed smoothly toward NormalisedPeakFraction (no flat cap).
        const double knee = 0.90;
        if (shape > knee)
            shape = knee + (NormalisedPeakFraction - knee) * Math.Tanh((shape - knee) / (NormalisedPeakFraction - knee));
        return AmplitudeMetres * shape;
    }

    public override void WriteFingerprint(BinaryWriter w)
    {
        w.Write(Seed); w.Write(AmplitudeMetres);
        w.Write(BroadFrequency); w.Write(BroadPersistence);
        w.Write(RuggedFrequency); w.Write(RuggedPersistence);
        w.Write(DetailFrequency); w.Write(DetailPersistence);
    }
}

/// <summary>Seeded value-noise fBm over a unit direction: this project's own noise, not a decoded function. Public since plan 1645 (a planet pack's noise terms use it).</summary>
public static class ProceduralNoise
{
    /// <summary>fBm in about [-1, 1] (sd about 0.3): persistence-weighted octaves, each on a turned copy of the point.</summary>
    public static double Fbm(double x, double y, double z, double frequency, int octaves, double persistence, double lacunarity, int seed)
    {
        if (octaves < 1) octaves = 1;
        double sum = 0, amp = 1, norm = 0;
        double px = x * frequency, py = y * frequency, pz = z * frequency;
        for (int o = 0; o < octaves; o++)
        {
            sum += amp * ValueNoise(px, py, pz, seed + o * 7919);
            norm += amp;
            amp *= persistence;
            // Turn the lattice between octaves (a fixed rotation) so the cell axes do not line up across octaves.
            var nx = 0.80 * px - 0.60 * py;
            var ny = 0.48 * px + 0.64 * py + 0.60 * pz;
            var nz = -0.36 * px - 0.48 * py + 0.80 * pz;
            px = nx * lacunarity; py = ny * lacunarity; pz = nz * lacunarity;
        }
        return sum / norm;
    }

    /// <summary>A noise value mapped to [0, 1] with the stretch <see cref="ProceduralBodyTerrain.NoiseSpread"/>.</summary>
    public static double Unit(double noise)
    {
        var v = 0.5 + 0.5 * ProceduralBodyTerrain.NoiseSpread * noise;
        return v < 0 ? 0 : v > 1 ? 1 : v;
    }

    /// <summary>Trilinear value noise with a quintic fade, in [-1, 1].</summary>
    private static double ValueNoise(double x, double y, double z, int seed)
    {
        var xi = (int)Math.Floor(x); var yi = (int)Math.Floor(y); var zi = (int)Math.Floor(z);
        var fx = Fade(x - xi); var fy = Fade(y - yi); var fz = Fade(z - zi);
        var c00 = Lerp(Hash(xi, yi, zi, seed), Hash(xi + 1, yi, zi, seed), fx);
        var c10 = Lerp(Hash(xi, yi + 1, zi, seed), Hash(xi + 1, yi + 1, zi, seed), fx);
        var c01 = Lerp(Hash(xi, yi, zi + 1, seed), Hash(xi + 1, yi, zi + 1, seed), fx);
        var c11 = Lerp(Hash(xi, yi + 1, zi + 1, seed), Hash(xi + 1, yi + 1, zi + 1, seed), fx);
        return Lerp(Lerp(c00, c10, fy), Lerp(c01, c11, fy), fz);
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static double Fade(double t) => t * t * t * (t * (t * 6 - 15) + 10);

    private static double Hash(int x, int y, int z, int seed)
    {
        unchecked
        {
            uint h = (uint)seed * 0x9E3779B1u;
            h ^= (uint)x * 0x85EBCA6Bu; h = (h << 13) | (h >> 19);
            h ^= (uint)y * 0xC2B2AE35u; h = (h << 13) | (h >> 19);
            h ^= (uint)z * 0x27D4EB2Fu;
            h ^= h >> 16; h *= 0x7FEB352Du; h ^= h >> 15; h *= 0x846CA68Bu; h ^= h >> 16;
            return h / 2147483647.5 - 1.0;
        }
    }
}
