// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Sim.Scanning;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.Sim.Presentation;

/// <summary>One biome of a body's map for the scan map's legend: its display name and its map colour.</summary>
public readonly record struct ScanMapLegendEntry(string Name, byte R, byte G, byte B);

/// <summary>
/// What the scan map says about the point under the cursor (plan 1678): the geodetic latitude and longitude in degrees, the biome where the biome scan
/// covered the cell (null otherwise, or on a body without a biome map) and the height above sea level where an altimetry scan covered it.
/// </summary>
public readonly record struct ScanMapProbeInfo(double LatitudeDegrees, double LongitudeDegrees, string? Biome, double? AltitudeMetres);

/// <summary>Plan 1678: the text of the scan map's hover readout.</summary>
public static class ScanMapProbeText
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The readout's lines: the position, then the biome and the altitude when scanned.</summary>
    public static IReadOnlyList<string> Lines(ScanMapProbeInfo info)
    {
        var lines = new List<string>(3)
        {
            Txt.Get("#PERI_scan_probe_pos", info.LatitudeDegrees.ToString("0.0", Inv), info.LongitudeDegrees.ToString("0.0", Inv)),
        };
        if (info.Biome is { Length: > 0 } biome)
            lines.Add(Txt.Get("#PERI_scan_probe_biome", biome));
        if (info.AltitudeMetres is { } altitude)
            lines.Add(Txt.Get("#PERI_scan_probe_alt", HudText.FormatDistance(altitude)));
        return lines;
    }
}

public sealed partial class DemoFreePlaySession
{
    /// <summary>Plan 1678: the biomes of a body's map in the map's order, with their colours (the scan map's legend); empty for a body without one.</summary>
    public IReadOnlyList<ScanMapLegendEntry> ScanMapLegend(string bodyName)
    {
        if (Biomes is not { } lookup || FindBodyByName(bodyName) is not { } body || !lookup.Catalogue.TryGetMap(body.Id, out var map))
            return Array.Empty<ScanMapLegendEntry>();
        var names = lookup.BiomesOf(body.Id);
        var list = new List<ScanMapLegendEntry>(map.Attributes.Count);
        for (var i = 0; i < map.Attributes.Count; i++)
        {
            var a = map.Attributes[i];
            list.Add(new ScanMapLegendEntry(i < names.Count ? names[i].DisplayName : a.Name, a.R, a.G, a.B));
        }
        return list;
    }

    /// <summary>
    /// Plan 1678: the point of a body under the scan map's cursor (geodetic degrees, as the map draws): the biome where the biome scan covered the cell
    /// and the height where either altimetry scan did. Null for an unknown body.
    /// </summary>
    public ScanMapProbeInfo? ScanMapProbe(string bodyName, double latitudeDegrees, double longitudeDegrees)
    {
        if (FindBodyByName(bodyName) is not { } body)
            return null;
        latitudeDegrees = System.Math.Clamp(latitudeDegrees, -90.0, 90.0);
        longitudeDegrees = ScanMapBase.WrapDegrees(longitudeDegrees);
        var elevationLon = ScanMapBase.ElevationLongitudeOf(longitudeDegrees);
        const double Rad = System.Math.PI / 180.0;
        string? biome = null;
        if (Biomes is { } lookup && ScanMaps.IsScanned(bodyName, ScanBits.Biome, latitudeDegrees, elevationLon))
            biome = lookup.At(body.Id, latitudeDegrees * Rad, elevationLon * Rad)?.DisplayName;
        double? altitude = null;
        if (ElevationSampler is { } sampler && sampler.HasTerrain(body.Id)
            && (ScanMaps.IsScanned(bodyName, ScanBits.AltimetryLoRes, latitudeDegrees, elevationLon) || ScanMaps.IsScanned(bodyName, ScanBits.AltimetryHiRes, latitudeDegrees, elevationLon))
            && sampler.TryGetElevationMetres(body.Id, latitudeDegrees * Rad, elevationLon * Rad, out var h))
            altitude = h;
        return new ScanMapProbeInfo(latitudeDegrees, longitudeDegrees, biome, altitude);
    }

    private Periapsis.Sim.Bodies.BodyRecord? FindBodyByName(string bodyName)
    {
        foreach (var b in World.Bodies)
            if (string.Equals(b.Name, bodyName, StringComparison.Ordinal))
                return b;
        return null;
    }
}
