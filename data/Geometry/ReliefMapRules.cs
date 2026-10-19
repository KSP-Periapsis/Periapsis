// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Threading.Tasks;

namespace Periapsis.Data.Geometry;

/// <summary>
/// Plan 372: the relief maps of a body's far globe. From the body's own elevation (the height map or the procedural sampler, through a
/// <c>(latitude, longitude) -> metres</c> function) this bakes, in the same layout as the colour map (<see cref="EquirectMap"/>: column = longitude / 2 pi,
/// row 0 = the south), (1) the slope of the ground east and north in metres per metre (a tangent-space normal map as two numbers per texel), and (2) the
/// horizon elevation angle in eight compass directions (a cheap self-shadow map: a texel is in shadow when the sun is below the horizon in the sun's direction).
/// The globe's shader (<c>godot/Scripts/GlobeShader.cs</c>) does the lighting arithmetic; <see cref="ShadowFactor"/> is its CPU twin.
/// </summary>
public static class ReliefMapRules
{
    /// <summary>Slope map size in texels (heights are sampled at this size; the horizon map is a quarter of it).</summary>
    public const int SlopeWidth = 2048;

    public const int SlopeHeight = 1024;

    public const int HorizonWidth = 1024;

    public const int HorizonHeight = 512;

    /// <summary>Compass directions of the horizon map: index k looks along azimuth k x 45 degrees (0 north, 90 east).</summary>
    public const int Azimuths = 8;

    /// <summary>
    /// The heights are multiplied by this before the slopes and horizons are taken. Real relief is one per cent of a planet's radius, which from orbit shades as
    /// a faint texture; 2 reads as mountains without being a caricature, and it is small enough that the near terrain (drawn true) takes over without a jump.
    /// </summary>
    public const double VerticalExaggeration = 2.0;

    /// <summary>The largest horizon angle stored, radians (40 degrees); a byte of 255 is this.</summary>
    public const double MaxHorizonRadians = 0.7;

    /// <summary>Half width of the shadow edge in sun elevation, radians (3 degrees): shadows are soft because the horizon map is coarse.</summary>
    public const double ShadowSoftnessRadians = 0.05;

    /// <summary>Horizon samples along each direction, the first at <see cref="FirstStepTexels"/> horizon texels and the last at <see cref="LastStepTexels"/>.</summary>
    public const int HorizonSteps = 14;

    public const double FirstStepTexels = 0.75;

    public const double LastStepTexels = 24.0;

    /// <summary>The result of one bake. Slopes are per texel of the slope map, horizons per texel of the horizon map, both row 0 = south.</summary>
    public sealed class Bake
    {
        public int SlopeWidthTexels { get; init; }
        public int SlopeHeightTexels { get; init; }
        /// <summary>Gradient of the exaggerated height along east, metres per metre.</summary>
        public float[] SlopeEast { get; init; } = Array.Empty<float>();
        /// <summary>Gradient of the exaggerated height along north, metres per metre.</summary>
        public float[] SlopeNorth { get; init; } = Array.Empty<float>();
        public int HorizonWidthTexels { get; init; }
        public int HorizonHeightTexels { get; init; }
        /// <summary>RGBA bytes, azimuths 0 to 3 (north, north-east, east, south-east); a byte is the horizon angle over <see cref="MaxHorizonRadians"/>.</summary>
        public byte[] HorizonA { get; init; } = Array.Empty<byte>();
        /// <summary>RGBA bytes, azimuths 4 to 7 (south, south-west, west, north-west).</summary>
        public byte[] HorizonB { get; init; } = Array.Empty<byte>();
        public double MinElevationMetres { get; init; }
        public double MaxElevationMetres { get; init; }
        public double MaxElevationLatitudeRadians { get; init; }
        public double MaxElevationLongitudeRadians { get; init; }
        /// <summary>Largest slope magnitude, metres per metre.</summary>
        public double MaxSlope { get; init; }
        /// <summary>Mean horizon angle over every texel and direction, radians.</summary>
        public double MeanHorizonRadians { get; init; }
    }

    /// <summary>
    /// Bakes the relief maps. <paramref name="elevationMetres"/> takes latitude and longitude in radians (any longitude; the elevation convention of
    /// <see cref="EquirectMap"/>) and must be safe to call from several threads. <paramref name="seaIsFlat"/> clamps the heights at zero (the sea is drawn flat).
    /// </summary>
    public static Bake Compute(Func<double, double, double> elevationMetres, double radiusMetres, bool seaIsFlat,
        int slopeWidth = SlopeWidth, int slopeHeight = SlopeHeight, int maxParallelism = 0)
    {
        var options = new ParallelOptions { MaxDegreeOfParallelism = maxParallelism > 0 ? maxParallelism : Math.Max(1, Environment.ProcessorCount / 2) };
        var w = slopeWidth;
        var h = slopeHeight;
        var height = new float[w * h];
        var minMax = new double[h * 2];
        var maxAt = new int[h];
        Parallel.For(0, h, options, y =>
        {
            var lat = -Math.PI / 2.0 + (y + 0.5) * Math.PI / h;
            double lo = double.MaxValue, hi = double.MinValue;
            var hiX = 0;
            for (var x = 0; x < w; x++)
            {
                var lon = (x + 0.5) / w * (2.0 * Math.PI);
                var e = elevationMetres(lat, lon);
                if (seaIsFlat && e < 0.0)
                    e = 0.0;
                if (e < lo) lo = e;
                if (e > hi) { hi = e; hiX = x; }
                height[y * w + x] = (float)(e * VerticalExaggeration);
            }
            minMax[y * 2] = lo;
            minMax[y * 2 + 1] = hi;
            maxAt[y] = hiX;
        });
        double minE = double.MaxValue, maxE = double.MinValue;
        var maxRow = 0;
        for (var y = 0; y < h; y++)
        {
            if (minMax[y * 2] < minE) minE = minMax[y * 2];
            if (minMax[y * 2 + 1] > maxE) { maxE = minMax[y * 2 + 1]; maxRow = y; }
        }

        // Slopes: central differences over the true ground distances (east spacing shrinks with the cosine of latitude).
        var slopeE = new float[w * h];
        var slopeN = new float[w * h];
        var northStep = radiusMetres * Math.PI / h;
        var maxSlopeByRow = new double[h];
        Parallel.For(0, h, options, y =>
        {
            var lat = -Math.PI / 2.0 + (y + 0.5) * Math.PI / h;
            var eastStep = Math.Max(radiusMetres * Math.Cos(lat) * 2.0 * Math.PI / w, northStep * 0.02);
            var yUp = Math.Min(y + 1, h - 1);
            var yDown = Math.Max(y - 1, 0);
            var span = (yUp - yDown) * northStep;
            double rowMax = 0.0;
            for (var x = 0; x < w; x++)
            {
                var xe = x + 1 == w ? 0 : x + 1;
                var xw = x == 0 ? w - 1 : x - 1;
                var se = (height[y * w + xe] - height[y * w + xw]) / (2.0 * eastStep);
                var sn = (height[yUp * w + x] - height[yDown * w + x]) / span;
                slopeE[y * w + x] = (float)se;
                slopeN[y * w + x] = (float)sn;
                var m = Math.Sqrt(se * se + sn * sn);
                if (m > rowMax) rowMax = m;
            }
            maxSlopeByRow[y] = rowMax;
        });
        double maxSlope = 0.0;
        for (var y = 0; y < h; y++)
            maxSlope = Math.Max(maxSlope, maxSlopeByRow[y]);

        var (horizonA, horizonB, meanHorizon) = Horizons(height, w, h, w / 2, h / 2, radiusMetres, options);

        return new Bake
        {
            SlopeWidthTexels = w,
            SlopeHeightTexels = h,
            SlopeEast = slopeE,
            SlopeNorth = slopeN,
            HorizonWidthTexels = w / 2,
            HorizonHeightTexels = h / 2,
            HorizonA = horizonA,
            HorizonB = horizonB,
            MinElevationMetres = minE,
            MaxElevationMetres = maxE,
            MaxElevationLatitudeRadians = -Math.PI / 2.0 + (maxRow + 0.5) * Math.PI / h,
            MaxElevationLongitudeRadians = (maxAt[maxRow] + 0.5) / w * (2.0 * Math.PI),
            MaxSlope = maxSlope,
            MeanHorizonRadians = meanHorizon,
        };
    }

    private static (byte[] A, byte[] B, double Mean) Horizons(float[] height, int w, int h, int hw, int hh, double radius, ParallelOptions options)
    {
        // The horizon grid is the height grid averaged down by the ratio of the two sizes.
        var fx = w / hw;
        var fy = h / hh;
        var grid = new float[hw * hh];
        for (var y = 0; y < hh; y++)
            for (var x = 0; x < hw; x++)
            {
                double sum = 0.0;
                for (var j = 0; j < fy; j++)
                    for (var i = 0; i < fx; i++)
                        sum += height[(y * fy + j) * w + x * fx + i];
                grid[y * hw + x] = (float)(sum / (fx * fy));
            }

        var a = new byte[hw * hh * 4];
        var b = new byte[hw * hh * 4];
        var texelAngle = Math.PI / hh;
        var growth = Math.Pow(LastStepTexels / FirstStepTexels, 1.0 / (HorizonSteps - 1));
        var sinAz = new double[Azimuths];
        var cosAz = new double[Azimuths];
        for (var k = 0; k < Azimuths; k++)
        {
            sinAz[k] = Math.Sin(k * Math.PI / 4.0);
            cosAz[k] = Math.Cos(k * Math.PI / 4.0);
        }
        var rowSum = new double[hh];
        Parallel.For(0, hh, options, y =>
        {
            var lat = -Math.PI / 2.0 + (y + 0.5) * Math.PI / hh;
            var sinLat = Math.Sin(lat);
            var cosLat = Math.Cos(lat);
            double total = 0.0;
            for (var x = 0; x < hw; x++)
            {
                var lon = (x + 0.5) / hw * (2.0 * Math.PI);
                var h0 = grid[y * hw + x];
                for (var k = 0; k < Azimuths; k++)
                {
                    var best = 0.0;
                    var theta = FirstStepTexels * texelAngle;
                    for (var s = 0; s < HorizonSteps; s++, theta *= growth)
                    {
                        var sinT = Math.Sin(theta);
                        var cosT = Math.Cos(theta);
                        var sinLat2 = Math.Clamp(sinLat * cosT + cosLat * sinT * cosAz[k], -1.0, 1.0);
                        var lat2 = Math.Asin(sinLat2);
                        var lon2 = lon + Math.Atan2(sinAz[k] * sinT * cosLat, cosT - sinLat * sinLat2);
                        var hd = Sample(grid, hw, hh, lat2, lon2);
                        // In the tangent frame of the texel: the other point's offset sideways and up, over the sphere's own curve.
                        var rd = radius + hd;
                        var up = rd * cosT - (radius + h0);
                        var along = rd * sinT;
                        var angle = Math.Atan2(up, along);
                        if (angle > best) best = angle;
                    }
                    if (best > MaxHorizonRadians) best = MaxHorizonRadians;
                    total += best;
                    var value = (byte)Math.Round(best / MaxHorizonRadians * 255.0);
                    var target = k < 4 ? a : b;
                    target[(y * hw + x) * 4 + (k & 3)] = value;
                }
            }
            rowSum[y] = total;
        });
        double all = 0.0;
        for (var y = 0; y < hh; y++)
            all += rowSum[y];
        return (a, b, all / (hw * (double)hh * Azimuths));
    }

    /// <summary>Bilinear height at a latitude and longitude (longitude wraps, latitude clamps), grid texel centres at half texels, row 0 = south.</summary>
    private static double Sample(float[] grid, int w, int h, double lat, double lon)
    {
        var u = lon / (2.0 * Math.PI);
        u -= Math.Floor(u);
        var fx = u * w - 0.5;
        var fy = Math.Clamp((lat + Math.PI / 2.0) / Math.PI, 0.0, 1.0) * h - 0.5;
        var x0 = (int)Math.Floor(fx);
        var y0 = (int)Math.Floor(fy);
        var tx = fx - x0;
        var ty = fy - y0;
        var xa = ((x0 % w) + w) % w;
        var xb = (xa + 1) % w;
        var ya = Math.Clamp(y0, 0, h - 1);
        var yb = Math.Clamp(y0 + 1, 0, h - 1);
        var top = grid[ya * w + xa] * (1.0 - tx) + grid[ya * w + xb] * tx;
        var bottom = grid[yb * w + xa] * (1.0 - tx) + grid[yb * w + xb] * tx;
        return top * (1.0 - ty) + bottom * ty;
    }

    /// <summary>
    /// The share of the sun's light that reaches a texel (1 lit, 0 in shadow): a smoothstep over <see cref="ShadowSoftnessRadians"/> either side of the horizon angle
    /// in the sun's direction. The globe's shader does the same arithmetic.
    /// </summary>
    public static double ShadowFactor(double sunElevationRadians, double horizonRadians, double softnessRadians = ShadowSoftnessRadians)
    {
        var t = Math.Clamp((sunElevationRadians - (horizonRadians - softnessRadians)) / (2.0 * softnessRadians), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    /// <summary>
    /// The horizon angle in the sun's compass direction from the eight stored ones, interpolated between the two neighbouring directions
    /// (<paramref name="azimuthRadians"/>: 0 north, growing toward east).
    /// </summary>
    public static double HorizonAt(ReadOnlySpan<double> horizonsByAzimuth, double azimuthRadians)
    {
        var f = azimuthRadians / (2.0 * Math.PI) * Azimuths;
        f -= Math.Floor(f / Azimuths) * Azimuths;
        var i0 = (int)Math.Floor(f) % Azimuths;
        var i1 = (i0 + 1) % Azimuths;
        var t = f - Math.Floor(f);
        return horizonsByAzimuth[i0] * (1.0 - t) + horizonsByAzimuth[i1] * t;
    }
}
