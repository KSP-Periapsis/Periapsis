// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using SysMath = System.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>The drawn motion of something floating (plan 411): a rise and a lean, from the sea's swell where it floats.</summary>
/// <param name="HeightMetres">Rise of the drawn pose along up, metres (a few centimetres).</param>
/// <param name="SlopeX">Lean slope along the first tangent axis the head passes (the surface gradient scaled to radians, at most about one degree).</param>
/// <param name="SlopeY">Lean slope along the second axis.</param>
/// <param name="SlopeZ">Lean slope along the third axis.</param>
public readonly record struct WaveBob(double HeightMetres, double SlopeX, double SlopeY, double SlopeZ)
{
    /// <summary>No motion.</summary>
    public static WaveBob None => default;
}

/// <summary>
/// The gentle bob of a craft or swimmer on the water (plan 411): visual only, never fed back into the sim (the pose handed to the renderer is moved, the vessel's state is not). The
/// swell is the first two octaves of the water shader's own wave field (cells 32 m and 16 m, drifting with the shader's time) at the body-local tile position of the object, the
/// same hash and the same smoothing as <c>WaterShader</c>, so the object rises and leans with the waves drawn around it. Amplitude is <see cref="AmplitudeMetres"/> (a few
/// centimetres), the lean at most <see cref="MaxTiltRadians"/> (about one degree), both faded out for a large craft by <see cref="SizeFade"/>. [H]
/// </summary>
public static class WaveBobRules
{
    /// <summary>Rise at the crest of the swell, metres.</summary>
    public const double AmplitudeMetres = 0.05;

    /// <summary>The largest lean, radians (about 0.95 degrees).</summary>
    public const double MaxTiltRadians = 0.0165;

    /// <summary>Lean in radians per unit of swell height per metre of ground.</summary>
    public const double TiltGain = 0.35;

    /// <summary>The wave tiling period of the water shader, metres.</summary>
    public const double TilePeriodMetres = 4096.0;

    /// <summary>The share of the motion kept by an object of this size: all of it up to 3 m across, none from 25 m, a smooth step between.</summary>
    public static double SizeFade(double extentMetres)
    {
        var t = SysMath.Clamp((extentMetres - 3.0) / (25.0 - 3.0), 0.0, 1.0);
        return 1.0 - t * t * (3.0 - 2.0 * t);
    }

    /// <summary>
    /// The bob at a body-local tile position (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>, metres, taken modulo 4,096 as the water mesh does) and a shader time
    /// in seconds, for something <paramref name="extentMetres"/> across.
    /// </summary>
    public static WaveBob At(double x, double y, double z, double timeSeconds, double extentMetres)
    {
        var fade = SizeFade(extentMetres);
        if (fade <= 0.0)
            return WaveBob.None;
        var h = Swell(x, y, z, timeSeconds);
        const double e = 1.5;
        var gx = (Swell(x + e, y, z, timeSeconds) - Swell(x - e, y, z, timeSeconds)) / (2 * e);
        var gy = (Swell(x, y + e, z, timeSeconds) - Swell(x, y - e, z, timeSeconds)) / (2 * e);
        var gz = (Swell(x, y, z + e, timeSeconds) - Swell(x, y, z - e, timeSeconds)) / (2 * e);
        double Lean(double g) => SysMath.Clamp(g * TiltGain, -MaxTiltRadians, MaxTiltRadians) * fade;
        return new WaveBob(h * AmplitudeMetres * fade, Lean(gx), Lean(gy), Lean(gz));
    }

    /// <summary>The swell at a tile position and shader time: about -1 to 1, the water shader's first two octaves (cells 128 and 256 over the 4,096 m tile) centred on their mean.</summary>
    public static double Swell(double x, double y, double z, double timeSeconds)
    {
        var t = timeSeconds * 0.6;
        double sum = 0.0, amp = 1.0, norm = 0.0;
        var cells = 128;
        for (var k = 0; k < 2; k++)
        {
            var cellMetres = TilePeriodMetres / cells;
            sum += amp * ValueNoise(x + t * cellMetres * 0.3, y, z + t * cellMetres * 0.2, cells);
            norm += amp;
            amp *= 0.55;
            cells *= 2;
        }
        return (sum / norm - 0.5) * 2.0;
    }

    /// <summary>The water shader's <c>vnoise</c>: trilinear value noise on <paramref name="cells"/> cells over the tile, smoothed, wrapping.</summary>
    public static double ValueNoise(double x, double y, double z, int cells)
    {
        var scale = cells / TilePeriodMetres;
        var qx = x * scale;
        var qy = y * scale;
        var qz = z * scale;
        var ix = SysMath.Floor(qx);
        var iy = SysMath.Floor(qy);
        var iz = SysMath.Floor(qz);
        var fx = Smooth(qx - ix);
        var fy = Smooth(qy - iy);
        var fz = Smooth(qz - iz);
        var bx = (int)ix;
        var by = (int)iy;
        var bz = (int)iz;
        double Corner(int dx, int dy, int dz) => Hash(bx + dx, by + dy, bz + dz, cells);
        double Lerp(double a, double b, double f) => a + (b - a) * f;
        var c00 = Lerp(Corner(0, 0, 0), Corner(1, 0, 0), fx);
        var c10 = Lerp(Corner(0, 1, 0), Corner(1, 1, 0), fx);
        var c01 = Lerp(Corner(0, 0, 1), Corner(1, 0, 1), fx);
        var c11 = Lerp(Corner(0, 1, 1), Corner(1, 1, 1), fx);
        return Lerp(Lerp(c00, c10, fy), Lerp(c01, c11, fy), fz);
    }

    private static double Smooth(double f) => f * f * (3.0 - 2.0 * f);

    /// <summary>The water shader's <c>hash3</c> (a power-of-two <paramref name="cells"/>: the wrap is a mask), 0 to 1.</summary>
    public static double Hash(int px, int py, int pz, int cells)
    {
        var mask = cells - 1;
        unchecked
        {
            var h = (uint)(px & mask) * 73856093u ^ (uint)(py & mask) * 19349663u ^ (uint)(pz & mask) * 83492791u;
            h ^= h >> 15;
            h *= 0x2c1b3c6du;
            h ^= h >> 12;
            h *= 0x297a2d39u;
            h ^= h >> 15;
            return (h & 0xffffffu) / 16777215.0;
        }
    }
}
