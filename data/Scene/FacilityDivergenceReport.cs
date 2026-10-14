// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Reports the divergence between the data-derived site position and the hardcoded
/// StockPad* values in DemoFreePlaySession (docs/17 §7.2/§7.3, umbrella decision 10).
/// This is a report, not an assertion — it surfaces the measurement for the user to decide.
/// </summary>
public sealed class FacilityDivergenceReport
{
    /// <summary>Data-derived site latitude in degrees (from 0C1973EC direction vector).</summary>
    public double DataLatitudeDegrees { get; init; }

    /// <summary>Data-derived site longitude in degrees.</summary>
    public double DataLongitudeDegrees { get; init; }

    /// <summary>Data-derived site altitude above the body surface in metres.</summary>
    public double DataAltitudeMetres { get; init; }

    /// <summary>Hardcoded StockPadLatitudeDegrees from DemoFreePlaySession.</summary>
    public double StockLatitudeDegrees { get; init; }

    /// <summary>Hardcoded StockPadLongitudeDegrees from DemoFreePlaySession.</summary>
    public double StockLongitudeDegrees { get; init; }

    /// <summary>Hardcoded StockPadHeightAbovePlateauMetres from DemoFreePlaySession.</summary>
    public double StockHeightAbovePlateauMetres { get; init; }

    /// <summary>Separation between data-derived and stock positions in metres (great-circle on body surface).</summary>
    public double SeparationMetres { get; init; }

    /// <summary>
    /// Build the divergence report from a SerializedFile containing the 0C1973EC placement component.
    /// </summary>
    /// <param name="sf">The SerializedFile (typically sharedassets9.assets).</param>
    /// <param name="bodyRadiusMetres">The body's radius in metres (e.g. 600000 for the home body).</param>
    /// <param name="stockLat">Hardcoded StockPadLatitudeDegrees.</param>
    /// <param name="stockLon">Hardcoded StockPadLongitudeDegrees.</param>
    /// <param name="stockHeight">Hardcoded StockPadHeightAbovePlateauMetres.</param>
    public static FacilityDivergenceReport? Build(
        SerializedFile sf,
        double bodyRadiusMetres,
        double stockLat,
        double stockLon,
        double stockHeight)
    {
        Guard.ThrowIfNull(sf);

        // Find the 0C1973EC component on the placement node (the one whose GameObject is "Kerbin" or similar)
        var placements = SceneStaticObjectPlacement.ReadAll(sf);

        // Find the placement with a valid direction vector
        SceneStaticObjectPlacement? sitePlacement = null;
        foreach (var p in placements)
        {
            if (p.DirectionVector.HasValue)
            {
                // The site placement is the one on the main placement node
                // For the home body, this is typically the one with the largest custom data
                if (sitePlacement == null || p.CustomDataLength > sitePlacement.CustomDataLength)
                    sitePlacement = p;
            }
        }

        if (sitePlacement == null || sitePlacement.DirectionVector == null)
            return null;

        var dir = sitePlacement.DirectionVector.Value;
        double vx = dir.X, vy = dir.Y, vz = dir.Z;

        // Convert direction vector to (lat, lon, alt) — inline geodetic from CorpusFrame logic
        double r = System.Math.Sqrt(vx * vx + vy * vy + vz * vz);
        double lat = 0, lon = 0, alt = 0;
        if (r > 1e-15)
        {
            lat = System.Math.Asin(System.Math.Clamp(vy / r, -1.0, 1.0)) * 180.0 / System.Math.PI;
            lon = System.Math.Atan2(vz, vx) * 180.0 / System.Math.PI;
            alt = r - bodyRadiusMetres;
        }

        // Compute separation between data-derived and stock positions
        double dLat = (lat - stockLat) * System.Math.PI / 180.0;
        double dLon = (lon - stockLon) * System.Math.PI / 180.0;
        double lat1 = stockLat * System.Math.PI / 180.0;
        double lat3 = lat * System.Math.PI / 180.0;

        // Haversine formula for great-circle distance
        double a = System.Math.Sin(dLat / 2) * System.Math.Sin(dLat / 2)
                 + System.Math.Cos(lat1) * System.Math.Cos(lat3)
                 * System.Math.Sin(dLon / 2) * System.Math.Sin(dLon / 2);
        double c = 2 * System.Math.Atan2(System.Math.Sqrt(a), System.Math.Sqrt(1 - a));
        double separation = bodyRadiusMetres * c;

        return new FacilityDivergenceReport
        {
            DataLatitudeDegrees = lat,
            DataLongitudeDegrees = lon,
            DataAltitudeMetres = alt,
            StockLatitudeDegrees = stockLat,
            StockLongitudeDegrees = stockLon,
            StockHeightAbovePlateauMetres = stockHeight,
            SeparationMetres = separation,
        };
    }
}
