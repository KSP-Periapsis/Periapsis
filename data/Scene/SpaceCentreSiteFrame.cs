// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using GVec = Periapsis.Data.Geometry.Vec3d;

namespace Periapsis.Data.Scene;

/// <summary>
/// The pose of the space-centre site in a body's body-fixed frame (plan 262): where the site's local origin is, and where its
/// three axes point. Both presentation heads need this, so it is derived once, here, from geodetic directions and from nothing
/// that belongs to an engine.
/// </summary>
/// <remarks>
/// <para><b>Site-local coordinates</b> are the numbers the facility prefabs are authored in (docs/17 §5): metres, with the
/// facility nodes at y = 24.8 and the pad at x = +450. Three measured facts fix how they sit on the ground (docs/17 §7.1, plan
/// 059):</para>
/// <list type="bullet">
/// <item>the runway runs from its <c>End09</c> marker at site-local x = −1303 to <c>End27</c> at x = +1125, and the sim's own
/// threshold and far end (<c>DemoFreePlaySession.StockRunway*Degrees</c>, taken from the same markers) are 2427 m apart on a
/// 090° line: <b>site +X is east</b>;</item>
/// <item>the pad (x = +450) lies east of the assembly building (x = −200), the same fact;</item>
/// <item>the runway (z = +491) lies north of the pad: the sim's threshold latitude is 0.047° (496 m) north of the pad's:
/// <b>site +Z is north</b>. Site +Y is the local vertical (up).</item>
/// </list>
/// <para>East, north and up are taken at the anchor from its latitude and longitude (<c>Frames.BodyFixedFrame</c>
/// convention: longitude = atan2(y, x), pole +Z), not from any engine axes. The anchor is the pad's spawn marker: the sim
/// puts the pad at <c>ResolvePadBodyFixedPosition</c> and the whole site hangs off the marker, whose site-local position
/// depends on the facility tier.</para>
/// <para><b>Handedness.</b> The prefab numbers are Unity-authored (left-handed), and (east, up, north) taken as (x, y, z) is a
/// mirror of the right-handed body-fixed frame: <see cref="LocalDirectionToBodyFixed"/> has determinant −1 as a matrix. That is the
/// same reflection <c>.mu</c> models take on import (docs/23 §1): a head that draws facility meshes right-handed applies the one
/// reflection to the mesh and uses the frame as it is.</para>
/// <para>The site is a flat plane tangent at the anchor, as Unity builds it: a point 1.8 km away is not on the sphere. This
/// type does not bend it.</para>
/// </remarks>
public sealed class SpaceCentreSiteFrame
{
    /// <summary>Body-fixed position of the anchor (the pad spawn marker), metres.</summary>
    public GVec AnchorBodyFixed { get; }

    /// <summary>Site-local position of the anchor (the pad spawn marker's offset in the site), metres.</summary>
    public (double X, double Y, double Z) AnchorSiteLocal { get; }

    /// <summary>Unit vector, body-fixed: local east at the anchor. Site +X.</summary>
    public GVec East { get; }

    /// <summary>Unit vector, body-fixed: local north at the anchor. Site +Z.</summary>
    public GVec North { get; }

    /// <summary>Unit vector, body-fixed: the anchor's radial direction (up). Site +Y.</summary>
    public GVec Up { get; }

    /// <summary>Latitude of the anchor, radians.</summary>
    public double LatitudeRadians { get; }

    /// <summary>Longitude of the anchor, radians (atan2(y, x)).</summary>
    public double LongitudeRadians { get; }

    private SpaceCentreSiteFrame(
        GVec anchor, (double X, double Y, double Z) anchorLocal, GVec east, GVec north, GVec up, double lat, double lon)
    {
        AnchorBodyFixed = anchor;
        AnchorSiteLocal = anchorLocal;
        East = east;
        North = north;
        Up = up;
        LatitudeRadians = lat;
        LongitudeRadians = lon;
    }

    /// <summary>
    /// Builds the frame.
    /// </summary>
    /// <param name="anchorBodyFixed">Body-fixed position of the pad spawn marker (the sim's pad position), metres.</param>
    /// <param name="anchorSiteLocal">The same marker's site-local position (<see cref="FacilitySelection.SpawnMarkerSiteOffset"/>).</param>
    public static SpaceCentreSiteFrame Create(GVec anchorBodyFixed, (double X, double Y, double Z) anchorSiteLocal)
    {
        var r = anchorBodyFixed.Length;
        if (r <= 0)
            throw new ArgumentException("The anchor must not be the body centre.", nameof(anchorBodyFixed));
        var lat = Math.Asin(Math.Clamp(anchorBodyFixed.Z / r, -1.0, 1.0));
        var lon = Math.Atan2(anchorBodyFixed.Y, anchorBodyFixed.X);
        var cosLat = Math.Cos(lat);
        if (Math.Abs(cosLat) < 1e-9)
            throw new ArgumentException("East and north are undefined at a pole.", nameof(anchorBodyFixed));
        var sinLat = Math.Sin(lat);
        var cosLon = Math.Cos(lon);
        var sinLon = Math.Sin(lon);

        var east = new GVec(-sinLon, cosLon, 0);
        var north = new GVec(-sinLat * cosLon, -sinLat * sinLon, cosLat);
        var up = new GVec(cosLat * cosLon, cosLat * sinLon, sinLat);
        return new SpaceCentreSiteFrame(anchorBodyFixed, anchorSiteLocal, east, north, up, lat, lon);
    }

    /// <summary>
    /// A frame given by the body-fixed images of the local axes (plan 346): where a surface object stands and which way its authored
    /// +X, +Y and +Z point. Unlike <see cref="Create"/> the three need not be east, up and north (the properties of those names then hold the
    /// images of X, Y and Z, which is what the heads use). The local origin is the anchor.
    /// </summary>
    /// <param name="originBodyFixed">Body-fixed position of the local origin, metres.</param>
    /// <param name="xAxis">Body-fixed image of local +X (unit).</param>
    /// <param name="yAxis">Body-fixed image of local +Y (unit).</param>
    /// <param name="zAxis">Body-fixed image of local +Z (unit).</param>
    public static SpaceCentreSiteFrame FromBasis(GVec originBodyFixed, GVec xAxis, GVec yAxis, GVec zAxis)
    {
        var r = originBodyFixed.Length;
        if (r <= 0)
            throw new ArgumentException("The origin must not be the body centre.", nameof(originBodyFixed));
        var lat = Math.Asin(Math.Clamp(originBodyFixed.Z / r, -1.0, 1.0));
        var lon = Math.Atan2(originBodyFixed.Y, originBodyFixed.X);
        return new SpaceCentreSiteFrame(originBodyFixed, (0, 0, 0), xAxis, zAxis, yAxis, lat, lon);
    }

    /// <summary>Body-fixed position of site-local (0, 0, 0).</summary>
    public GVec OriginBodyFixed => LocalToBodyFixed((0, 0, 0));

    /// <summary>Site-local point (metres) to body-fixed metres.</summary>
    public GVec LocalToBodyFixed((double X, double Y, double Z) local) =>
        AnchorBodyFixed + LocalDirectionToBodyFixed(
            (local.X - AnchorSiteLocal.X, local.Y - AnchorSiteLocal.Y, local.Z - AnchorSiteLocal.Z));

    /// <summary>Site-local free vector (metres or unit) to a body-fixed vector: x east, y up, z north.</summary>
    public GVec LocalDirectionToBodyFixed((double X, double Y, double Z) local) =>
        East * local.X + Up * local.Y + North * local.Z;

    /// <summary>Body-fixed point to site-local metres (the plane's coordinates: components along east, up and north).</summary>
    public (double X, double Y, double Z) BodyFixedToLocal(GVec bodyFixed)
    {
        var d = bodyFixed - AnchorBodyFixed;
        return (d.Dot(East) + AnchorSiteLocal.X, d.Dot(Up) + AnchorSiteLocal.Y, d.Dot(North) + AnchorSiteLocal.Z);
    }

    /// <summary>
    /// Compass heading of a body-fixed direction at the anchor, degrees clockwise from north in [0, 360): the angle of its
    /// horizontal part measured from north toward east.
    /// </summary>
    public double HeadingDegrees(GVec bodyFixedDirection)
    {
        var heading = Math.Atan2(bodyFixedDirection.Dot(East), bodyFixedDirection.Dot(North)) * 180.0 / Math.PI;
        return heading < 0 ? heading + 360.0 : heading;
    }
}
