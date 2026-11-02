// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;

namespace Periapsis.Sim.Scanning;

/// <summary>The nearest revealed anomaly of the body (plan 1416).</summary>
/// <param name="Name">The anomaly's name, or "?" when only the anomaly scan (not the detail scan) has covered it.</param>
/// <param name="DistanceMetres">Great-circle distance over the surface from the point below the vessel.</param>
/// <param name="BearingDegrees">Initial compass bearing to it, 0 to 360 (north 0, east 90).</param>
/// <param name="Detailed">True when the detail scan covered it (the name is shown).</param>
public readonly record struct ScanInstrumentAnomaly(string Name, double DistanceMetres, double BearingDegrees, bool Detailed);

/// <summary>
/// The instruments readout of a vessel (plan 1416, S7 of plan 1400): what the scans of the body have revealed about the ground below it. A field is null when the scan that gives it has not covered
/// the cell under the vessel (the mod's panel shows nothing for unscanned ground, <b>[P]</b>, README of github.com/S-C-A-N/SCANsat, read 2026-11-02; which scan gates which row is our choice <b>[H]</b>).
/// </summary>
public sealed class ScanInstrumentReadout
{
    public required string Body { get; init; }

    /// <summary>Latitude and geodetic longitude of the point below, degrees.</summary>
    public required double LatitudeDegrees { get; init; }

    public required double LongitudeDegrees { get; init; }

    /// <summary>Altitude above sea level in metres.</summary>
    public required double AltitudeMetres { get; init; }

    /// <summary>The terrain height under the vessel, metres (an altimetry scan, either resolution, covers the cell).</summary>
    public double? TerrainMetres { get; init; }

    /// <summary>The slope in degrees over a 3 by 3 grid of points 5 m apart (the high-resolution altimetry scan covers the cell).</summary>
    public double? SlopeDegrees { get; init; }

    /// <summary>The biome's display name (the biome scan covers the cell).</summary>
    public string? Biome { get; init; }

    /// <summary>The abundance of each resource of the body at this point, as a fraction of 1 (a resource scan covers the cell); empty when none does.</summary>
    public IReadOnlyList<(string Name, double Fraction)> Resources { get; init; } = Array.Empty<(string, double)>();

    /// <summary>The nearest anomaly the anomaly scan has revealed on the body, or null when none is.</summary>
    public ScanInstrumentAnomaly? Anomaly { get; init; }
}

/// <summary>The arithmetic of the instruments (plan 1416): slope on a 3 by 3 grid and distance and bearing over a sphere. Pure.</summary>
public static class ScanInstrumentMath
{
    /// <summary>The spacing of the slope grid in metres (the mod's slope is "a 3 x 3 grid about 5 m" apart, <b>[P]</b> README).</summary>
    public const double SlopeSpacingMetres = 5.0;

    /// <summary>
    /// The slope in degrees at an elevation-convention latitude and longitude (radians): the nine heights of a grid <paramref name="spacing"/> metres apart round the point, combined by Horn's
    /// weights (the gradient of the whole 3 by 3 patch). Null when any height is missing.
    /// </summary>
    public static double? SlopeDegrees(Func<double, double, double?> heightAt, double latitude, double longitude, double radius, double spacing = SlopeSpacingMetres)
    {
        var dLat = spacing / radius;
        var dLon = spacing / (radius * System.Math.Max(System.Math.Cos(latitude), 0.01));
        var z = new double[3, 3]; // [row north to south, column west to east]
        for (var row = 0; row < 3; row++)
            for (var col = 0; col < 3; col++)
            {
                if (heightAt(latitude + (1 - row) * dLat, longitude + (col - 1) * dLon) is not { } h)
                    return null;
                z[row, col] = h;
            }
        var dx = ((z[0, 2] + 2.0 * z[1, 2] + z[2, 2]) - (z[0, 0] + 2.0 * z[1, 0] + z[2, 0])) / (8.0 * spacing);
        var dy = ((z[0, 0] + 2.0 * z[0, 1] + z[0, 2]) - (z[2, 0] + 2.0 * z[2, 1] + z[2, 2])) / (8.0 * spacing);
        return System.Math.Atan(System.Math.Sqrt(dx * dx + dy * dy)) * 180.0 / System.Math.PI;
    }

    /// <summary>The great-circle distance in metres and the initial bearing in degrees (0 to 360, north 0, east 90) from one point to another, latitudes and longitudes in degrees on a sphere of <paramref name="radius"/>.</summary>
    public static (double DistanceMetres, double BearingDegrees) DistanceAndBearing(double latFrom, double lonFrom, double latTo, double lonTo, double radius)
    {
        const double Rad = System.Math.PI / 180.0;
        var p1 = latFrom * Rad;
        var p2 = latTo * Rad;
        var dl = (lonTo - lonFrom) * Rad;
        var a = System.Math.Sin((p2 - p1) / 2.0);
        var b = System.Math.Sin(dl / 2.0);
        var h = a * a + System.Math.Cos(p1) * System.Math.Cos(p2) * b * b;
        var distance = 2.0 * radius * System.Math.Asin(System.Math.Min(1.0, System.Math.Sqrt(h)));
        var y = System.Math.Sin(dl) * System.Math.Cos(p2);
        var x = System.Math.Cos(p1) * System.Math.Sin(p2) - System.Math.Sin(p1) * System.Math.Cos(p2) * System.Math.Cos(dl);
        var bearing = System.Math.Atan2(y, x) / Rad;
        return (distance, (bearing + 360.0) % 360.0);
    }

    /// <summary>The nearest anomaly of a body the scans have revealed (at least known), from a point; null when none.</summary>
    public static ScanInstrumentAnomaly? NearestAnomaly(AnomalyCatalogue catalogue, ScanCoverageStore store, string body, double radius, double latitudeDegrees, double geodeticLongitudeDegrees)
    {
        ScanInstrumentAnomaly? best = null;
        foreach (var (anomaly, reveal) in catalogue.Revealed(store, body))
        {
            var (distance, bearing) = DistanceAndBearing(latitudeDegrees, geodeticLongitudeDegrees, anomaly.LatitudeDegrees, anomaly.GeodeticLongitudeDegrees, radius);
            if (best is { } current && current.DistanceMetres <= distance)
                continue;
            var detailed = reveal == AnomalyReveal.Detailed;
            best = new ScanInstrumentAnomaly(detailed ? anomaly.Name : "?", distance, bearing, detailed);
        }
        return best;
    }
}
