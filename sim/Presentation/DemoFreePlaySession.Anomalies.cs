// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Scene;
using Periapsis.Sim.Scanning;

namespace Periapsis.Sim.Presentation;

/// <summary>An anomaly on the big map: name, geodetic position and how much the scans revealed (plan 1406).</summary>
public readonly record struct ScanMapAnomaly(string Name, double LatitudeDegrees, double LongitudeDegrees, bool Detailed);

/// <summary>Plan 1406 (S6 of plan 1400): the anomalies of the world and what the scans revealed of them.</summary>
public sealed partial class DemoFreePlaySession
{
    private AnomalyCatalogue? _anomalies;

    /// <summary>Reads the install's placed surface objects, called once on first use. The head sets it; null leaves the catalogue empty.</summary>
    public Func<IReadOnlyList<SurfaceObjectRecord>?>? SurfaceObjectReader { get; set; }

    /// <summary>The anomalies of this game, built on first use (positions on the natural ground).</summary>
    public AnomalyCatalogue Anomalies
    {
        get
        {
            if (_anomalies is not null)
                return _anomalies;
            IReadOnlyList<SurfaceObjectRecord>? records = null;
            try
            {
                records = SurfaceObjectReader?.Invoke();
            }
            catch (Exception)
            {
                // The scene file could not be read: no anomalies.
            }
            var sampler = ElevationSampler;
            return _anomalies = AnomalyCatalogue.FromInstall(records, World.Bodies, id => SurfaceSites.NaturalGround(sampler, id));
        }
    }

    private AnomalyCatalogue? _places;

    /// <summary>Plan 1415: every named placed surface object of the install, facilities included (a contract waypoint's <c>pqsCity</c>).</summary>
    private AnomalyCatalogue NamedPlaces
    {
        get
        {
            if (_places is not null)
                return _places;
            IReadOnlyList<SurfaceObjectRecord>? records = null;
            try
            {
                records = SurfaceObjectReader?.Invoke();
            }
            catch (Exception)
            {
                // unreadable scene file: no named places
            }
            var sampler = ElevationSampler;
            return _places = AnomalyCatalogue.FromInstall(records, World.Bodies, id => SurfaceSites.NaturalGround(sampler, id), includeFacilities: true);
        }
    }

    /// <summary>Plan 1415: where the named place of a body stands (geodetic degrees), or null.</summary>
    public (double Latitude, double Longitude)? CityPlace(string bodyName, string city) =>
        NamedPlaces.OfBody(bodyName).FirstOrDefault(a => string.Equals(a.Name, city, StringComparison.Ordinal)) is { } found ? (found.LatitudeDegrees, found.GeodeticLongitudeDegrees) : null;

    /// <summary>Replaces the catalogue (a test).</summary>
    public void SetAnomalies(AnomalyCatalogue catalogue) => _anomalies = catalogue ?? AnomalyCatalogue.Empty;

    /// <summary>What the scans revealed of an anomaly.</summary>
    public AnomalyReveal AnomalyRevealOf(SurfaceAnomaly anomaly) => AnomalyCatalogue.Reveal(ScanMaps, anomaly);

    /// <summary>The anomalies of a body the scans revealed, as big-map markers (geodetic degrees).</summary>
    public IReadOnlyList<ScanMapAnomaly> ScanMapAnomalies(string bodyName)
    {
        var list = new List<ScanMapAnomaly>();
        foreach (var (a, reveal) in Anomalies.Revealed(ScanMaps, bodyName))
            list.Add(new ScanMapAnomaly(a.Name, a.LatitudeDegrees, a.GeodeticLongitudeDegrees, reveal == AnomalyReveal.Detailed));
        return list;
    }
}
