// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Career;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.CommNet;

/// <summary>
/// One ground station: a fixed place on a body (commnet step 02). Every station is a relay and is connected to home by definition; its power is the deep space network's, set by the
/// tracking station's level, not by the station.
/// </summary>
/// <param name="Id">A stable id within the set: <c>home</c> for the space centre, <c>dish-N</c> for the remote stations in the install's file order.</param>
/// <param name="Name">The name the install gives it (an install string shown to the player, never written into project text); empty when it has none.</param>
/// <param name="BodyId">The body it stands on.</param>
/// <param name="LatitudeRadians">Geodetic latitude, in the convention the pad constants use.</param>
/// <param name="LongitudeRadians">Longitude, in the same convention.</param>
/// <param name="AltitudeMetres">Height of the station's network node above the body's datum radius.</param>
/// <param name="IsHome">True for the space centre.</param>
public sealed record GroundStation(string Id, string Name, int BodyId, double LatitudeRadians, double LongitudeRadians, double AltitudeMetres, bool IsHome)
{
    /// <summary>Every station relays other vessels' signals.</summary>
    public bool IsRelay => true;

    /// <summary>Every station is connected to the home network.</summary>
    public bool IsHomeConnected => true;

    /// <summary>The station's position in the body's fixed frame (z along the rotation axis), metres from the body's centre.</summary>
    public Vec3 BodyFixedPosition(double bodyRadiusMetres) => BodyFixedFrame.ToCartesian(LatitudeRadians, LongitudeRadians, bodyRadiusMetres + AltitudeMetres);

    /// <summary>
    /// The station's position in the body-centred inertial frame at <paramref name="universalTime"/>: the fixed position turned by the body's rotation angle
    /// (<see cref="BodyRecord.RotationAngleAt"/>), the arithmetic the space centre site uses.
    /// </summary>
    public Vec3 InertialPosition(BodyRecord body, double universalTime)
    {
        Guard.ThrowIfNull(body);
        return BodyFixedFrame.ToInertial(BodyFixedPosition(body.EquatorialRadius ?? 0.0), body.RotationAngleAt(universalTime));
    }
}

/// <summary>
/// The ground stations of a game (commnet step 02): the space centre and the remote stations of the install. Pure data; a game option decides whether the remote ones count
/// (<see cref="Active"/>, step 08 sets it).
/// </summary>
public sealed class GroundStationSet
{
    /// <summary>The empty set (no install data, or a body without a radius).</summary>
    public static readonly GroundStationSet Empty = new(Array.Empty<GroundStation>());

    /// <summary>Every station: the home first, then the remote ones in file order.</summary>
    public IReadOnlyList<GroundStation> Stations { get; }

    /// <summary>The space centre's station, or null.</summary>
    public GroundStation? Home => Stations.FirstOrDefault(s => s.IsHome);

    /// <summary>A set over <paramref name="stations"/>.</summary>
    public GroundStationSet(IEnumerable<GroundStation> stations) => Stations = stations.ToList();

    /// <summary>The stations a game uses: all of them, or only the space centre's when remote stations are off.</summary>
    public IReadOnlyList<GroundStation> Active(bool includeRemote = true) => includeRemote ? Stations : Stations.Where(s => s.IsHome).ToList();

    /// <summary>
    /// Builds the set from what the install holds. The space centre's place is its placed object's frame (<see cref="SurfaceObjectFrames"/>, standing on <paramref name="ground"/> when given), its
    /// height that of the object plus its <c>CommNetNode</c> child; a remote station's is the stored latitude, longitude and altitude as they are. A station on a body that is not in
    /// <paramref name="bodies"/> is left out.
    /// </summary>
    /// <param name="data">The install's stations.</param>
    /// <param name="bodies">The world's bodies (a station needs its body's radius only to be placed; the set itself stores angles and a height).</param>
    /// <param name="ground">The natural ground height, or null to stand the space centre on the datum.</param>
    public static GroundStationSet FromInstall(GroundStationData? data, IReadOnlyList<BodyRecord> bodies, SurfaceObjectFrames.GroundHeight? ground = null)
    {
        Guard.ThrowIfNull(bodies);
        if (data is null)
            return Empty;
        var stations = new List<GroundStation>();
        if (data.Home is { } home && bodies.FirstOrDefault(b => b.Id == home.Record.BodyId) is { EquatorialRadius: { } radius }
            && SurfaceObjectFrames.Create(home.Record, radius, ground) is { } frame)
        {
            var origin = frame.OriginBodyFixed;
            var originHeight = origin.Length - radius;
            stations.Add(new GroundStation("home", home.DisplayName, home.Record.BodyId, frame.LatitudeRadians, frame.LongitudeRadians,
                originHeight + (home.NodeHeightMetres ?? 0.0), IsHome: true));
        }
        var n = 0;
        foreach (var dish in data.Dishes)
        {
            if (bodies.All(b => b.Id != dish.BodyId))
                continue;
            n++;
            stations.Add(new GroundStation("dish-" + n.ToString(System.Globalization.CultureInfo.InvariantCulture), dish.DisplayName, dish.BodyId,
                dish.Latitude * System.Math.PI / 180.0, dish.Longitude * System.Math.PI / 180.0, dish.Altitude, IsHome: false));
        }
        return new GroundStationSet(stations);
    }
}

/// <summary>
/// The deep space network's power (commnet step 02). The install holds no figure for it: the tracking station's three levels each list a "Max DSN Power" stat whose number is not in any
/// file (<c>docs/17</c> section 5.4), so the figures are the limits table's <c>dsnPower</c> rows (<see cref="FacilityLimitsTable"/>): since plan 444 the wiki's 2 Gm, 50 Gm and 250 Gm
/// (<c>[P]</c>, <see cref="CommNetTuning.WikiCommNetUrl"/>), replaced by any limits file the owner gives. A station's power is the level's figure times the game's DSN multiplier.
/// </summary>
public static class DsnPowerRules
{
    /// <summary>The power at a tracking station level in metres, or null when the table records none for that level.</summary>
    public static double? AtLevel(FacilityLimitsTable table, int level)
    {
        Guard.ThrowIfNull(table);
        return table.For(FacilityBuildings.TrackingStation, level).DsnPower;
    }

    /// <summary>The three levels' powers (levels 1 to 3), each null where not recorded.</summary>
    public static double?[] ByLevel(FacilityLimitsTable table) => new[] { AtLevel(table, 1), AtLevel(table, 2), AtLevel(table, 3) };

    /// <summary>A station's power given the level's figure and the game's multiplier; null when the figure is not recorded.</summary>
    public static double? StationPower(double? levelPower, double multiplier = 1.0) => levelPower is { } p ? p * multiplier : null;
}
