// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>Plan 484: where a place on a body's surface lies from another, in words ("142 km W of the space centre").</summary>
public static class SurfacePlaces
{
    private static readonly string[] Points = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

    /// <summary>
    /// The distance along the surface and the compass bearing (degrees clockwise from north, 0 to 360) from <paramref name="from"/> to <paramref name="to"/>, both body-fixed points of the same body
    /// (their lengths do not matter, the direction does), on a sphere of <paramref name="radiusMetres"/>. East is the direction of increasing longitude, as in <see cref="BodyFixedFrame"/>.
    /// </summary>
    public static (double DistanceMetres, double BearingDegrees) Between(Vec3 from, Vec3 to, double radiusMetres)
    {
        var (lat1, lon1, _) = BodyFixedFrame.ToSpherical(from);
        var (lat2, lon2, _) = BodyFixedFrame.ToSpherical(to);
        var dLon = lon2 - lon1;
        var cosAngle = System.Math.Clamp(Vec3.Dot(from.Normalized, to.Normalized), -1.0, 1.0);
        var y = System.Math.Sin(dLon) * System.Math.Cos(lat2);
        var x = (System.Math.Cos(lat1) * System.Math.Sin(lat2)) - (System.Math.Sin(lat1) * System.Math.Cos(lat2) * System.Math.Cos(dLon));
        var bearing = System.Math.Atan2(y, x) * 180.0 / System.Math.PI;
        return (System.Math.Acos(cosAngle) * radiusMetres, (bearing + 360.0) % 360.0);
    }

    /// <summary>The eight-point compass word of a bearing in degrees ("N", "NE", ... "NW").</summary>
    public static string Compass(double bearingDegrees)
    {
        var index = (int)System.Math.Round(((bearingDegrees % 360.0) + 360.0) % 360.0 / 45.0) % 8;
        return Points[index];
    }

    /// <summary>"142 km W", or "here" within a hundred metres.</summary>
    public static string Describe(double distanceMetres, double bearingDegrees) =>
        distanceMetres < 100.0 ? "here" : FlightToolText.Distance(distanceMetres) + " " + Compass(bearingDegrees);

    /// <summary>Plan 587: "at the space centre" within a kilometre, else "4.2 km NE of the space centre" (<paramref name="landmark"/> is "the space centre").</summary>
    public static string DescribeFrom(double distanceMetres, double bearingDegrees, string landmark) =>
        distanceMetres < 1000.0 ? "at " + landmark : FlightToolText.Distance(distanceMetres) + " " + Compass(bearingDegrees) + " of " + landmark;
}
