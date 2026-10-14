// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Frames;

/// <summary>
/// Pure spherical ↔ Cartesian conversion within a single body's <see cref="FrameId.BodyFixed"/> frame
/// (plan 007, Block S1). No <c>BodyRecord</c> dependency: radius is a plain parameter here, not looked
/// up from a body, so this is reusable for any sphere.
///
/// Geodetic longitude (<see cref="ToSpherical"/> / <see cref="ToCartesian"/>) is
/// <c>atan2(Y, X)</c> with lon 0 on +X. Elevation maps and the quadsphere use a
/// different longitude — <see cref="ToElevationSpherical"/> — because the mesh is
/// Y-up after the display swap: <c>atan2(X, Y)</c>, matching
/// <c>Quadsphere.EquirectUv</c> / <c>BodyElevationSampler.SampleOne</c>
/// (<c>u = lon/(2π) + 0.5</c>). Sampling height with geodetic lon puts the pad
/// under the right landmass at the wrong texel (ocean vs plateau).
///
/// Axis choice (judgement call, not dictated by the sampler): the body's rotation/polar axis is
/// <c>+Z</c>, with the equator in the X-Y plane and longitude 0 on <c>+X</c>. This matches the rest of
/// <c>sim/</c>'s Z-up inertial convention — <c>TwoBody.ElementsFromState</c> takes orbital inclination
/// from <c>h.Z</c>, and the presentation layer swaps Y↔Z specifically because sim space is Z-up and
/// Unity is Y-up (see the "Z-up sim → Y-up Unity" swap at the sim→render boundary). Using +Z as the
/// body-fixed pole keeps a body's own spin axis on the same axis as everything else in this frame
/// family, rather than introducing a second "up" just for surface coordinates.
/// </summary>
public static class BodyFixedFrame
{
    /// <summary>
    /// Body-fixed Cartesian → spherical. Inverse of <see cref="ToCartesian"/> at matching radius.
    /// At the body centre (radius 0) latitude/longitude are undefined by construction; this returns
    /// <c>(0, 0, 0)</c> rather than throwing or producing NaN. At either pole, longitude is likewise
    /// undefined (any value samples the same texel row); this returns 0 there too, matching
    /// <c>System.Math.Atan2(0, 0)</c>'s own convention.
    /// </summary>
    public static (double LatitudeRadians, double LongitudeRadians, double Radius) ToSpherical(
        Vec3 bodyFixedPosition)
    {
        var radius = bodyFixedPosition.Magnitude;
        if (radius == 0)
            return (0.0, 0.0, 0.0);

        // asin domain-clamped: z/radius can drift fractionally outside [-1, 1] from floating-point
        // error even though it is mathematically within range.
        var sinLat = System.Math.Clamp(bodyFixedPosition.Z / radius, -1.0, 1.0);
        var latitude = System.Math.Asin(sinLat);
        var longitude = System.Math.Atan2(bodyFixedPosition.Y, bodyFixedPosition.X);

        return (latitude, longitude, radius);
    }

    /// <summary>
    /// Spherical → body-fixed Cartesian. Inverse of <see cref="ToSpherical"/> at matching radius
    /// (round-trips within float64 precision away from the poles/centre, where longitude is inherently
    /// degenerate — see that method's remarks).
    /// </summary>
    public static Vec3 ToCartesian(double latitudeRadians, double longitudeRadians, double radius)
    {
        var cosLat = System.Math.Cos(latitudeRadians);
        var x = radius * cosLat * System.Math.Cos(longitudeRadians);
        var y = radius * cosLat * System.Math.Sin(longitudeRadians);
        var z = radius * System.Math.Sin(latitudeRadians);

        return new Vec3(x, y, z);
    }

    /// <summary>
    /// Lat/lon for elevation maps and quadsphere UVs at a body-fixed point.
    /// Latitude matches <see cref="ToSpherical"/>. Longitude is
    /// <c>atan2(X, Y)</c> — the Y-up mesh convention after the Z-up → Y-up
    /// display swap (<c>atan2(X, Z)</c> in Unity). <see cref="ToSpherical"/>
    /// uses <c>atan2(Y, X)</c>; sampling that at the pad hits a different
    /// texel than the mesh paints, so the deck sits under the right landmass
    /// but at the wrong height.
    /// </summary>
    public static (double LatitudeRadians, double LongitudeRadians, double Radius) ToElevationSpherical(
        Vec3 bodyFixedPosition)
    {
        var radius = bodyFixedPosition.Magnitude;
        if (radius == 0)
            return (0.0, 0.0, 0.0);

        var sinLat = System.Math.Clamp(bodyFixedPosition.Z / radius, -1.0, 1.0);
        var latitude = System.Math.Asin(sinLat);
        var longitude = System.Math.Atan2(bodyFixedPosition.X, bodyFixedPosition.Y);
        return (latitude, longitude, radius);
    }

    /// <summary>
    /// Inverse of <see cref="ToElevationSpherical"/>: <c>x = r cosLat sin(lon)</c>,
    /// <c>y = r cosLat cos(lon)</c>, <c>z = r sin(lat)</c> — not <see cref="ToCartesian"/>,
    /// which pairs with <see cref="ToSpherical"/>'s <c>atan2(Y, X)</c> instead and places a point at
    /// the wrong longitude when fed elevation-map lat/lon. Duplicated (by design, not oversight) at
    /// <c>data/Scene/LaunchSiteDecalCatalog.ElevationLatLonToUnit</c>, which cannot reference
    /// <c>sim/</c>.
    /// </summary>
    public static Vec3 FromElevationSpherical(double latitudeRadians, double longitudeRadians, double radius)
    {
        var cosLat = System.Math.Cos(latitudeRadians);
        var x = radius * cosLat * System.Math.Sin(longitudeRadians);
        var y = radius * cosLat * System.Math.Cos(longitudeRadians);
        var z = radius * System.Math.Sin(latitudeRadians);

        return new Vec3(x, y, z);
    }

    /// <summary>
    /// Body-fixed Cartesian → inertial at rotation angle θ about the +Z pole.
    /// Sign is <c>R_z(+θ)</c> — prograde (anticlockwise seen from +Z/north). A body-fixed
    /// surface point at (R, 0, 0) moves toward +Y as θ increases, i.e. east in the
    /// geodetic frame. This matches the planet's real spin direction and the navball's
    /// right-handed triad (plan 059).
    /// </summary>
    public static Vec3 ToInertial(Vec3 bodyFixed, double rotationAngleRadians)
    {
        var c = System.Math.Cos(rotationAngleRadians);
        var s = System.Math.Sin(rotationAngleRadians);
        return new Vec3(
            bodyFixed.X * c - bodyFixed.Y * s,
            bodyFixed.X * s + bodyFixed.Y * c,
            bodyFixed.Z);
    }

    /// <summary>Inertial → body-fixed. Inverse of <see cref="ToInertial"/> (<c>R_z(−θ)</c>).</summary>
    public static Vec3 FromInertial(Vec3 inertial, double rotationAngleRadians) =>
        ToInertial(inertial, -rotationAngleRadians);

    /// <summary>
    /// Inertial velocity of a point fixed on the rotating body: <c>ω × r</c> with
    /// <c>ω = (0, 0, +2π / T)</c> — prograde, matching <see cref="ToInertial"/>'s <c>R_z(+θ)</c>.
    /// Zero when <paramref name="rotationPeriodSeconds"/> is null or not positive.
    /// </summary>
    public static Vec3 SurfaceVelocity(Vec3 inertialPosition, double? rotationPeriodSeconds)
    {
        if (rotationPeriodSeconds is not double period || period <= 0)
            return Vec3.Zero;

        var omegaZ = 2.0 * System.Math.PI / period;
        return new Vec3(
            -omegaZ * inertialPosition.Y,
            omegaZ * inertialPosition.X,
            0);
    }
}
