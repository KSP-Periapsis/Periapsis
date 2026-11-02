// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Sim.Scanning;

namespace Periapsis.Sim.Presentation;

/// <summary>Plan 1416 (S7 of plan 1400): the instruments readout of a vessel, from the scans of the body below it.</summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>
    /// What the scans have revealed of the ground under a vessel (default: the controlled one): its place, and for each scan type that covers the cell the terrain height, the slope, the biome, the
    /// resource abundances and the nearest revealed anomaly. Null when the vessel has no body position. Reads the terrain at nine points and the biome and resource fields once: cheap enough for a few Hz.
    /// </summary>
    public ScanInstrumentReadout? ScanInstrumentsOf(int vesselIndex = -1)
    {
        if (vesselIndex < 0)
            vesselIndex = PrimaryVesselIndex;
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return null;
        var entry = World.Vessels[vesselIndex];
        if (!TryScanBody(vesselIndex, entry, out var body, out var position, out _) || body.Name is not { Length: > 0 } bodyName)
            return null;
        var sample = SampleAt(body, position, World.UniversalTime, false);
        var geodetic = ScanMapBase.GeodeticLongitudeOf(sample.LongitudeDegrees);
        var radius = body.EquatorialRadius ?? 1.0;
        var maps = ScanMaps;
        bool Covered(int bit) => maps.IsScanned(bodyName, bit, sample.LatitudeDegrees, sample.LongitudeDegrees);
        const double Rad = System.Math.PI / 180.0;
        var lat = sample.LatitudeDegrees * Rad;
        var lon = sample.LongitudeDegrees * Rad;
        var sources = ScanMapSourcesFor(bodyName);
        double? terrain = null;
        double? slope = null;
        var altimetryHi = Covered(ScanBits.AltimetryHiRes);
        if (sources?.HeightAt is { } heightAt && (altimetryHi || Covered(ScanBits.AltimetryLoRes)))
        {
            terrain = heightAt(lat, lon);
            if (altimetryHi)
                slope = ScanInstrumentMath.SlopeDegrees(heightAt, lat, lon, radius);
        }
        string? biome = null;
        if (Biomes is { } lookup && Covered(ScanBits.Biome) && lookup.At(body.Id, lat, lon) is { } result)
            biome = result.DisplayName;
        var resources = new List<(string, double)>();
        if (sources is not null && (Covered(ScanBits.ResourceLoRes) || Covered(ScanBits.ResourceHiRes)))
            foreach (var resource in sources.Resources)
            {
                var fraction = resource.AbundanceAt(lat, lon);
                if (fraction > 0.0)
                    resources.Add((resource.Name, fraction));
            }
        return new ScanInstrumentReadout
        {
            Body = bodyName,
            LatitudeDegrees = sample.LatitudeDegrees,
            LongitudeDegrees = geodetic,
            AltitudeMetres = sample.Altitude,
            TerrainMetres = terrain,
            SlopeDegrees = slope,
            Biome = biome,
            Resources = resources,
            Anomaly = ScanInstrumentMath.NearestAnomaly(Anomalies, maps, bodyName, radius, sample.LatitudeDegrees, geodetic),
        };
    }
}
