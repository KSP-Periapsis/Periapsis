// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Data.Scene;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Frames;

namespace Periapsis.Sim.Scanning;

/// <summary>How much of an anomaly a scan has revealed (plan 1406).</summary>
public enum AnomalyReveal
{
    /// <summary>Its cell is not scanned for the anomaly bit.</summary>
    Hidden,

    /// <summary>Known: the anomaly scan (bit 16) covers its cell. The mod draws a "?".</summary>
    Known,

    /// <summary>Detailed: the anomaly-detail scan (bit 32) covers its cell as well. The mod draws the name.</summary>
    Detailed,
}

/// <summary>One surface anomaly: a placed monument or curiosity of a body (plan 1406, S6 of plan 1400).</summary>
/// <param name="Id">Stable id, <c>Body/Name</c> (the install's own names, data literals).</param>
/// <param name="Name">The object's name in the install.</param>
/// <param name="BodyName">The body it stands on.</param>
/// <param name="BodyId">The body's id.</param>
/// <param name="LatitudeDegrees">Latitude.</param>
/// <param name="GeodeticLongitudeDegrees">Longitude in the convention the big map and the pad constants show (atan2(Y, X) of the body-fixed point).</param>
/// <param name="ElevationLongitudeDegrees">Longitude in the elevation and scan-grid convention (<c>90 - geodetic</c>, wrapped).</param>
/// <param name="AltitudeMetres">Height of the object's origin above the datum.</param>
public sealed record SurfaceAnomaly(string Id, string Name, string BodyName, int BodyId, double LatitudeDegrees, double GeodeticLongitudeDegrees,
    double ElevationLongitudeDegrees, double AltitudeMetres);

/// <summary>
/// The anomalies of a world: every placed surface object of the install that is not a facility, launch site or ground station (docs/17 section 13), as positions. Scan state is a query on a
/// <see cref="ScanCoverageStore"/>: the mod marks an anomaly known when the cell under it is covered by the anomaly scan and detailed when the detail scan covers it too
/// (<b>[P]</b>, SCAN_Data/SCANdata.cs, https://raw.githubusercontent.com/S-C-A-N/SCANsat/master/SCANsat/SCAN_Data/SCANdata.cs, read as text 2026-11-02: <c>Known = isCovered(..., SCANtype.Anomaly)</c>,
/// <c>Detail = isCovered(..., SCANtype.AnomalyDetail)</c>). The mod builds its list from every <c>PQSCity</c> of a body (same file); which of the install's kinds it skips is not stated there, so skipping the
/// space centres, the airfield, the launch pads and the dishes is our choice <b>[H]</b>.
/// </summary>
public sealed class AnomalyCatalogue
{
    /// <summary>The scan bits (the mod's published values).</summary>
    public const int AnomalyBit = 16, DetailBit = 32;

    /// <summary>The empty catalogue.</summary>
    public static readonly AnomalyCatalogue Empty = new(Array.Empty<SurfaceAnomaly>());

    /// <summary>Every anomaly, in file order.</summary>
    public IReadOnlyList<SurfaceAnomaly> All { get; }

    /// <summary>A catalogue over <paramref name="anomalies"/>.</summary>
    public AnomalyCatalogue(IEnumerable<SurfaceAnomaly> anomalies) => All = anomalies.ToList();

    /// <summary>Whether a placed object is a facility, launch site or ground station rather than an anomaly [H].</summary>
    public static bool IsFacility(SurfaceObjectRecord record) =>
        record.Name is "KSC" or "KSC2" or "IslandAirfield" or "MobileLaunchPad"
        || record.Name.EndsWith("_Launch_Site", StringComparison.Ordinal)
        || record.Name.StartsWith("CommNetDish", StringComparison.Ordinal);

    /// <summary>
    /// Builds the catalogue from the install's surface objects. A record with no place or on a body not in <paramref name="bodies"/> is left out.
    /// </summary>
    /// <param name="records">The placed surface objects.</param>
    /// <param name="bodies">The world's bodies (radius for the place).</param>
    /// <param name="ground">The natural ground height of a body (by id), or null to stand on the datum.</param>
    /// <param name="includeFacilities">Plan 1415: keep the space centres, airfield, pads and dishes too (the named places a contract waypoint can stand at).</param>
    public static AnomalyCatalogue FromInstall(IReadOnlyList<SurfaceObjectRecord>? records, IReadOnlyList<BodyRecord> bodies, Func<int, SurfaceObjectFrames.GroundHeight?>? ground = null, bool includeFacilities = false)
    {
        if (records is null)
            return Empty;
        var list = new List<SurfaceAnomaly>();
        foreach (var record in records)
        {
            if (record.IsPrefabRoot || (!includeFacilities && IsFacility(record)))
                continue;
            var body = bodies.FirstOrDefault(b => b.Id == record.BodyId);
            if (body is not { EquatorialRadius: { } radius } || body.Name is not { Length: > 0 } bodyName)
                continue;
            if (SurfaceObjectFrames.Create(record, radius, ground?.Invoke(record.BodyId)) is not { } frame)
                continue;
            var p = frame.OriginBodyFixed;
            var r = p.Length;
            if (r <= 0)
                continue;
            var lat = System.Math.Asin(System.Math.Clamp(p.Z / r, -1.0, 1.0)) * 180.0 / System.Math.PI;
            var geodetic = System.Math.Atan2(p.Y, p.X) * 180.0 / System.Math.PI;
            list.Add(new SurfaceAnomaly(bodyName + "/" + record.Name, record.Name, bodyName, record.BodyId, lat, geodetic,
                ScanMapBase.ElevationLongitudeOf(geodetic), r - radius));
        }
        return new AnomalyCatalogue(list);
    }

    /// <summary>The anomalies of a body.</summary>
    public IEnumerable<SurfaceAnomaly> OfBody(string bodyName) => All.Where(a => string.Equals(a.BodyName, bodyName, StringComparison.Ordinal));

    /// <summary>The anomaly with an id, or null.</summary>
    public SurfaceAnomaly? Find(string id) => All.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.Ordinal));

    /// <summary>What the scans have revealed of an anomaly.</summary>
    public static AnomalyReveal Reveal(ScanCoverageStore store, SurfaceAnomaly anomaly)
    {
        if (!store.IsScanned(anomaly.BodyName, AnomalyBit, anomaly.LatitudeDegrees, anomaly.ElevationLongitudeDegrees))
            return AnomalyReveal.Hidden;
        return store.IsScanned(anomaly.BodyName, DetailBit, anomaly.LatitudeDegrees, anomaly.ElevationLongitudeDegrees) ? AnomalyReveal.Detailed : AnomalyReveal.Known;
    }

    /// <summary>The anomalies of a body at least as revealed as <paramref name="atLeast"/>, with their state.</summary>
    public IEnumerable<(SurfaceAnomaly Anomaly, AnomalyReveal Reveal)> Revealed(ScanCoverageStore store, string bodyName, AnomalyReveal atLeast = AnomalyReveal.Known)
    {
        foreach (var a in OfBody(bodyName))
        {
            var r = Reveal(store, a);
            if (r >= atLeast && r != AnomalyReveal.Hidden)
                yield return (a, r);
        }
    }
}
