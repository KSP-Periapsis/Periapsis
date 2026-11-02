// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Parts.Modules;

namespace Periapsis.Sim.Scanning;

/// <summary>A scanner carrier's place at one moment (plan 1402): latitude and longitude of the point below it in degrees (body-fixed, so body rotation is in it), altitude above the surface in metres, and whether the ground below is sunlit.</summary>
public readonly record struct ScanSample(double LatitudeDegrees, double LongitudeDegrees, double Altitude, bool Sunlit);

/// <summary>The body a scan happens over (plan 1402): its name (the store's key), its radius and its sphere of influence radius, both metres.</summary>
public readonly record struct ScanBody(string Name, double Radius, double SoiRadius);

/// <summary>
/// Plan 1402: one scanner's mark on a body's coverage and the walk along a ground track. The rule is the SCANsat mod's published one, <b>[P]</b> (SCANcontroller.cs doScanPass,
/// https://raw.githubusercontent.com/S-C-A-N/SCANsat/dev/SCANsat/SCANcontroller.cs and the master copy, read as text 2026-11-02): below the minimum altitude or above the maximum nothing is sensed (the floor held
/// 100 km under the sphere of influence, the ceiling at it); a sensor that needs light is skipped on the dark side; the half swath is the listed fov at or above the best altitude and shrinks linearly below it;
/// it is multiplied by the square root of the home radius over the body's radius (floored at 1, so a small body is covered faster) and held to 20 degrees; the footprint is the box of one-degree cells
/// from -f to +f1 around the cell under the craft in latitude (f the whole degrees of the fov, f1 = f plus the fov's fraction rounded) and the same in longitude stretched by 1/cos(latitude) (held to 120 degrees);
/// a box that runs past a pole folds back and shifts longitude by 180 degrees.
/// <para>
/// Ours, not the mod's: the track is stepped by <i>angle</i>, not by a time-warp resolution setting. Between two samples the interval is halved until the ground points are within
/// <see cref="StepDegrees"/> of each other and the interval is no longer than <c>maxInterval</c> (a fraction of the orbit, so a whole orbit between two samples is not mistaken for no movement), so the
/// result does not depend on the warp rate.
/// </para>
/// </summary>
public static class ScanPass
{
    /// <summary>The home body's radius the small-body scale compares with (metres) [P]: 600 km.</summary>
    public const double HomeRadius = 600_000.0;

    /// <summary>The largest half swath in degrees [P].</summary>
    public const double MaxFov = 20.0;

    /// <summary>The widest longitude half extent in degrees [P].</summary>
    public const double MaxLongitudeExtent = 120.0;

    /// <summary>Two samples farther apart than this (great circle, degrees) are split. Half a cell, so no cell the track crosses is jumped.</summary>
    public const double StepDegrees = 0.5;

    /// <summary>The most samples one <see cref="Run"/> takes (a guard; the track of any real orbit needs far fewer).</summary>
    public const int MaxSamples = 20_000;

    /// <summary>The half swath in degrees a scanner has at this altitude on this body, or 0 when it senses nothing there (altitude, light).</summary>
    public static double EffectiveFov(ScannerSpec spec, ScanBody body, double altitude, bool sunlit)
    {
        var soi = System.Math.Max(0.0, body.SoiRadius);
        if (spec.Refusal(altitude, sunlit, soi) is not null)
            return 0.0;
        var scale = System.Math.Sqrt(System.Math.Max(1.0, HomeRadius / System.Math.Max(1.0, body.Radius)));
        return System.Math.Min(spec.FovAt(altitude, soi) * scale, MaxFov);
    }

    /// <summary>Marks the footprint of one scanner at one sample. Returns the number of newly covered cells.</summary>
    public static int Mark(ScanCoverageStore store, ScanBody body, ScannerSpec spec, ScanSample at)
    {
        var fov = EffectiveFov(spec, body, at.Altitude, at.Sunlit);
        if (fov <= 0.0)
            return 0;
        var before = Total(store, body.Name, spec.TypeBits);
        var f = (int)fov;
        var f1 = f + (int)System.Math.Round(fov - f);
        var cx = ScanCoverage.XOf(at.LongitudeDegrees);
        var cy = ScanCoverage.YOf(at.LatitudeDegrees);
        for (var dy = -f; dy <= f1; dy++)
        {
            var y = cy + dy;
            var shift = 0;
            if (y < 0)
            {
                y = -y - 1;
                shift = 180;
            }
            else if (y >= ScanCoverage.Height)
            {
                y = 2 * ScanCoverage.Height - y - 1;
                shift = 180;
            }
            // Longitude extent grows toward the poles: fov over the cosine of the latitude of this row, held to 120 degrees.
            var rowLatitude = System.Math.Clamp(y - 90 + 0.5, -89.5, 89.5);
            var extent = System.Math.Min(fov / System.Math.Max(System.Math.Cos(rowLatitude * System.Math.PI / 180.0), 1e-9), MaxLongitudeExtent);
            var lf = (int)extent;
            var lf1 = lf + (int)System.Math.Round(extent - lf);
            for (var dx = -lf; dx <= lf1; dx++)
            {
                var x = ((cx + dx + shift) % ScanCoverage.Width + ScanCoverage.Width) % ScanCoverage.Width;
                store.Mark(body.Name, spec.TypeBits, x, y);
            }
        }
        return Total(store, body.Name, spec.TypeBits) - before;
    }

    private static int Total(ScanCoverageStore store, string body, int bits)
    {
        var n = 0;
        for (var b = 0; b < 31; b++)
            if ((bits & (1 << b)) != 0)
                n += store.Find(body, 1 << b)?.Count ?? 0;
        return n;
    }

    /// <summary>The great-circle angle in degrees between two samples' ground points.</summary>
    public static double AngleDegrees(ScanSample a, ScanSample b)
    {
        var la = a.LatitudeDegrees * System.Math.PI / 180.0;
        var lb = b.LatitudeDegrees * System.Math.PI / 180.0;
        var dlon = (a.LongitudeDegrees - b.LongitudeDegrees) * System.Math.PI / 180.0;
        var c = System.Math.Sin(la) * System.Math.Sin(lb) + System.Math.Cos(la) * System.Math.Cos(lb) * System.Math.Cos(dlon);
        return System.Math.Acos(System.Math.Clamp(c, -1.0, 1.0)) * 180.0 / System.Math.PI;
    }

    /// <summary>
    /// Scans from <paramref name="t0"/> to <paramref name="t1"/> along the track <paramref name="sampler"/> gives (null: no position then). The sample at <paramref name="t0"/> is taken as already marked
    /// (the previous call's end); the one at <paramref name="t1"/> is marked. Returns the number of samples taken (0 when the span is empty).
    /// </summary>
    public static int Run(ScanCoverageStore store, ScanBody body, IReadOnlyList<ScannerSpec> specs, double t0, double t1, double maxInterval, Func<double, ScanSample?> sampler)
    {
        if (t1 <= t0 || specs.Count == 0)
            return 0;
        var budget = MaxSamples;
        var start = sampler(t0);
        var end = sampler(t1);
        if (end is not { } e)
            return 0;
        MarkAll(store, body, specs, e);
        if (start is not { } s)
            return 1;
        Refine(store, body, specs, t0, s, t1, e, System.Math.Max(1e-3, maxInterval), sampler, ref budget, 0);
        return MaxSamples - budget + 2;
    }

    private static void MarkAll(ScanCoverageStore store, ScanBody body, IReadOnlyList<ScannerSpec> specs, ScanSample at)
    {
        foreach (var spec in specs)
            Mark(store, body, spec, at);
    }

    private static void Refine(ScanCoverageStore store, ScanBody body, IReadOnlyList<ScannerSpec> specs, double ta, ScanSample a, double tb, ScanSample b,
        double maxInterval, Func<double, ScanSample?> sampler, ref int budget, int depth)
    {
        if (budget <= 0 || depth > 40)
            return;
        if (tb - ta <= maxInterval && AngleDegrees(a, b) <= StepDegrees)
            return;
        var tm = 0.5 * (ta + tb);
        if (sampler(tm) is not { } m)
            return;
        budget--;
        MarkAll(store, body, specs, m);
        Refine(store, body, specs, ta, a, tm, m, maxInterval, sampler, ref budget, depth + 1);
        Refine(store, body, specs, tm, m, tb, b, maxInterval, sampler, ref budget, depth + 1);
    }
}
