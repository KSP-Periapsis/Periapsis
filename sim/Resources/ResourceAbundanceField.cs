// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Text;
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Resources;

/// <summary>
/// The seeded ore (resource) abundance field (plan 684, docs/25 §11): the fraction of 1 a drill or scanner finds at a point on a
/// body, deterministic for (game seed, body, resource, position).
/// <para>
/// <b>What is the install's.</b> The distribution numbers (<see cref="AbundanceDistribution"/>): a body with no presence or a
/// zero maximum has none anywhere, and every value lies within <c>MinAbundance</c>..<c>MaxAbundance</c> percent (stock
/// <c>Ore</c> 1..15 %), stored here as a fraction (0.01..0.15, shown x100). The per-game integer seed is the one the install's
/// saves keep at <c>ResourceScenario/RESOURCE_SETTINGS/GameSeed</c>.
/// </para>
/// <para>
/// <b>What is the owner's design [H] (2026-10-27), to be refitted from the Q-25 readings later.</b> Nothing in the data says what
/// <c>Variance</c> and <c>Dispersal</c> do or what function joins the seed to a place. Here: smooth value noise over the body-fixed
/// unit vector (three-dimensional, so it has no seam at the poles or the date line), a few octaves. <c>Dispersal</c> sets the
/// lattice frequency (cells per radius), <c>Variance</c> how much of the Min..Max span the noise uses (50 uses all of it, 0
/// gives the midpoint everywhere, more than 50 saturates at the ends), and <c>PresenceChance</c> below 100 is one deterministic
/// roll per (seed, body, resource) for whether the body has the resource at all. Every tuning number is in <see cref="Design"/>.
/// </para>
/// Cost: a handful of hashes and interpolations per call. Callers evaluate it when a drill run starts or a window is asked, and
/// cache it while the vessel sits still; it is never a per-frame cost.
/// </summary>
public static class ResourceAbundanceField
{
    /// <summary>The owner-design parameters of the field, in one place (docs/25 §11.8).</summary>
    public static class Design
    {
        /// <summary>Lattice cells per body radius, per unit of <c>Dispersal</c> (the lowest octave).</summary>
        public const double CellsPerDispersal = 1.0;

        /// <summary>The floor under the frequency so a body with a stored 0 dispersal still has a smooth field.</summary>
        public const double MinCells = 0.5;

        /// <summary>Octaves added over the base lattice, each at twice the frequency and <see cref="Gain"/> times the weight.</summary>
        public const int Octaves = 3;

        /// <summary>Weight of each octave relative to the one below it.</summary>
        public const double Gain = 0.5;

        /// <summary>The <c>Variance</c> at which the noise spans the whole Min..Max range.</summary>
        public const double FullSpanVariance = 50.0;

        /// <summary>Contrast applied to the summed noise around its middle so the field reaches both ends of its span (summed value noise piles up near the middle).</summary>
        public const double Contrast = 1.7;
    }

    /// <summary>A game seed made up for a new game (not from the clock alone: mixed so two games in one second differ). Non-negative, below 2^31 as the install's are.</summary>
    public static int NewSeed()
    {
        var bytes = Guid.NewGuid().ToByteArray();
        return BitConverter.ToInt32(bytes, 0) & int.MaxValue;
    }

    /// <summary>
    /// Whether <paramref name="distribution"/> puts the resource on this body at all: false for no presence or a zero maximum;
    /// for a <c>PresenceChance</c> under 100 one deterministic roll per (seed, body, resource).
    /// </summary>
    public static bool IsPresent(int seed, string bodyName, string resource, AbundanceDistribution distribution)
    {
        if (distribution.IsNone)
            return false;
        if (distribution.PresenceChance >= 100.0)
            return true;
        return Unit(Mix(Key(seed, bodyName, resource), 0x9E3779B97F4A7C15UL)) * 100.0 < distribution.PresenceChance;
    }

    /// <summary>
    /// The abundance (fraction of 1, 0.01..0.15 for stock <c>Ore</c>) at a point given as a body-fixed direction (any length but
    /// zero). 0 where the resource is absent from the body.
    /// </summary>
    public static double FractionAt(int seed, string bodyName, string resource, AbundanceDistribution distribution, Vec3 bodyFixedDirection)
    {
        if (!IsPresent(seed, bodyName, resource, distribution))
            return 0.0;
        var min = System.Math.Max(0.0, distribution.MinAbundance);
        var max = System.Math.Max(min, distribution.MaxAbundance);
        var length = bodyFixedDirection.Magnitude;
        if (length <= 0.0 || double.IsNaN(length) || double.IsInfinity(length))
            return (min + max) * 0.005;
        var u = bodyFixedDirection / length;

        var key = Key(seed, bodyName, resource);
        var cells = System.Math.Max(Design.MinCells, distribution.Dispersal * Design.CellsPerDispersal);
        double sum = 0.0, weight = 0.0, amplitude = 1.0;
        for (var o = 0; o < Design.Octaves; o++)
        {
            sum += amplitude * ValueNoise(key + (ulong)o * 0xD6E8FEB86659FD93UL, u.X * cells, u.Y * cells, u.Z * cells);
            weight += amplitude;
            amplitude *= Design.Gain;
            cells *= 2.0;
        }
        var n = sum / weight; // 0..1, bunched around 0.5
        var spread = System.Math.Clamp(distribution.Variance / Design.FullSpanVariance, 0.0, 2.0);
        var t = System.Math.Clamp(0.5 + (n - 0.5) * Design.Contrast * spread, 0.0, 1.0);
        return (min + t * (max - min)) / 100.0;
    }

    /// <summary>As <see cref="FractionAt"/> for a latitude and longitude in radians.</summary>
    public static double FractionAtLatLon(
        int seed, string bodyName, string resource, AbundanceDistribution distribution, double latitudeRadians, double longitudeRadians) =>
        FractionAt(seed, bodyName, resource, distribution, Frames.BodyFixedFrame.ToCartesian(latitudeRadians, longitudeRadians, 1.0));

    // ---- noise --------------------------------------------------------------------------------------------------------------------

    private static double ValueNoise(ulong key, double x, double y, double z)
    {
        var fx = System.Math.Floor(x);
        var fy = System.Math.Floor(y);
        var fz = System.Math.Floor(z);
        var ix = (long)fx;
        var iy = (long)fy;
        var iz = (long)fz;
        var tx = Fade(x - fx);
        var ty = Fade(y - fy);
        var tz = Fade(z - fz);
        var c000 = Lattice(key, ix, iy, iz);
        var c100 = Lattice(key, ix + 1, iy, iz);
        var c010 = Lattice(key, ix, iy + 1, iz);
        var c110 = Lattice(key, ix + 1, iy + 1, iz);
        var c001 = Lattice(key, ix, iy, iz + 1);
        var c101 = Lattice(key, ix + 1, iy, iz + 1);
        var c011 = Lattice(key, ix, iy + 1, iz + 1);
        var c111 = Lattice(key, ix + 1, iy + 1, iz + 1);
        var x00 = c000 + (c100 - c000) * tx;
        var x10 = c010 + (c110 - c010) * tx;
        var x01 = c001 + (c101 - c001) * tx;
        var x11 = c011 + (c111 - c011) * tx;
        var y0 = x00 + (x10 - x00) * ty;
        var y1 = x01 + (x11 - x01) * ty;
        return y0 + (y1 - y0) * tz;
    }

    private static double Fade(double t) => t * t * t * (t * (t * 6.0 - 15.0) + 10.0);

    private static double Lattice(ulong key, long x, long y, long z)
    {
        var h = Mix(key, (ulong)x);
        h = Mix(h, (ulong)y);
        h = Mix(h, (ulong)z);
        return Unit(h);
    }

    private static ulong Key(int seed, string bodyName, string resource)
    {
        var h = Mix(0x6A09E667F3BCC908UL, (ulong)(uint)seed);
        h = Mix(h, Fnv(bodyName));
        return Mix(h, Fnv(resource));
    }

    /// <summary>FNV-1a over the UTF-8 bytes: the same on every runtime (string.GetHashCode is not).</summary>
    private static ulong Fnv(string text)
    {
        var h = 14695981039346656037UL;
        foreach (var b in Encoding.UTF8.GetBytes(text ?? string.Empty))
        {
            h ^= b;
            h *= 1099511628211UL;
        }
        return h;
    }

    private static ulong Mix(ulong a, ulong b)
    {
        var z = a + 0x9E3779B97F4A7C15UL + (b << 6) + (b >> 2) + b * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    private static double Unit(ulong h) => (h >> 11) * (1.0 / 9007199254740992.0);
}
