// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Bodies;

/// <summary>
/// Where the sun is in a surface site's sky, and when it next reaches a given height (plan 219). Pure sim: the
/// sun is the root body (<c>ParentId is null</c>, as <c>ElectricalSystem.ComputeSunDirectionBodyFrame</c> finds it),
/// positions come from <see cref="BodyPropagator.ComputePositions"/>, and the site's frame is the body-fixed frame
/// rotated by <see cref="BodyRecord.RotationAngleAt"/> (geodetic latitude/longitude, as the pad constants are).
/// </summary>
public static class SiteDaylight
{
    /// <summary>Sun elevation (degrees above the local horizon) and azimuth (degrees clockwise from north).</summary>
    public static (double ElevationDegrees, double AzimuthDegrees) SunHorizontal(
        IReadOnlyList<BodyRecord> bodies, int bodyId, double latitudeRad, double longitudeRad, double ut)
    {
        var body = FindBody(bodies, bodyId);
        var positions = BodyPropagator.ComputePositions(bodies, ut);
        var sunId = FindSunId(bodies);
        var toSun = positions[sunId] - positions[bodyId];
        if (toSun.SqrMagnitude < 1e-12)
            return (0, 0);

        var theta = body.RotationAngleAt(ut);
        var sunBodyFixed = BodyFixedFrame.FromInertial(toSun.Normalized, theta);
        var up = BodyFixedFrame.ToCartesian(latitudeRad, longitudeRad, 1.0);
        var elevation = System.Math.Asin(System.Math.Clamp(Vec3.Dot(up, sunBodyFixed), -1.0, 1.0));

        var sinLat = System.Math.Sin(latitudeRad);
        var cosLat = System.Math.Cos(latitudeRad);
        var sinLon = System.Math.Sin(longitudeRad);
        var cosLon = System.Math.Cos(longitudeRad);
        var east = new Vec3(-sinLon, cosLon, 0);
        var north = new Vec3(-sinLat * cosLon, -sinLat * sinLon, cosLat);
        var azimuth = System.Math.Atan2(Vec3.Dot(sunBodyFixed, east), Vec3.Dot(sunBodyFixed, north));
        if (azimuth < 0)
            azimuth += 2.0 * System.Math.PI;
        return (elevation * 180.0 / System.Math.PI, azimuth * 180.0 / System.Math.PI);
    }

    /// <summary>Sun elevation in degrees above the site's horizon at <paramref name="ut"/>.</summary>
    public static double SunElevationDegrees(
        IReadOnlyList<BodyRecord> bodies, int bodyId, double latitudeRad, double longitudeRad, double ut) =>
        SunHorizontal(bodies, bodyId, latitudeRad, longitudeRad, ut).ElevationDegrees;

    /// <summary>
    /// The first UT at or after <paramref name="fromUt"/> where the sun crosses <paramref name="targetDegrees"/> going
    /// up (<paramref name="rising"/>) or down. Scans two rotation periods in steps of period/720, then bisects to 0.5 s.
    /// Throws when the body does not rotate or the sun never crosses the target (polar day or night).
    /// </summary>
    public static double NextUtWithSunElevation(
        IReadOnlyList<BodyRecord> bodies, int bodyId, double latitudeRad, double longitudeRad,
        double fromUt, double targetDegrees, bool rising)
    {
        var body = FindBody(bodies, bodyId);
        if (body.RotationPeriod is not double period || period <= 0)
            throw new InvalidOperationException($"Body {bodyId} has no rotation period; it has no day.");

        double F(double ut) => SunElevationDegrees(bodies, bodyId, latitudeRad, longitudeRad, ut) - targetDegrees;

        var step = period / 720.0;
        var steps = 1440;
        var t0 = fromUt;
        var f0 = F(t0);
        for (var i = 1; i <= steps; i++)
        {
            var t1 = fromUt + i * step;
            var f1 = F(t1);
            var crossing = rising ? (f0 < 0 && f1 >= 0) : (f0 > 0 && f1 <= 0);
            if (crossing)
            {
                var lo = t0;
                var hi = t1;
                while (hi - lo > 0.5)
                {
                    var mid = 0.5 * (lo + hi);
                    var fm = F(mid);
                    var below = rising ? fm < 0 : fm > 0;
                    if (below)
                        lo = mid;
                    else
                        hi = mid;
                }
                return 0.5 * (lo + hi);
            }
            t0 = t1;
            f0 = f1;
        }
        throw new InvalidOperationException(
            $"The sun never {(rising ? "rises" : "sets")} through {targetDegrees} degrees at this site within two days.");
    }

    private static BodyRecord FindBody(IReadOnlyList<BodyRecord> bodies, int bodyId)
    {
        foreach (var b in bodies)
            if (b.Id == bodyId)
                return b;
        throw new InvalidOperationException($"Body id {bodyId} not in catalogue.");
    }

    private static int FindSunId(IReadOnlyList<BodyRecord> bodies)
    {
        foreach (var b in bodies)
            if (b.ParentId is null)
                return b.Id;
        throw new InvalidOperationException("Catalogue has no root body (sun).");
    }
}
