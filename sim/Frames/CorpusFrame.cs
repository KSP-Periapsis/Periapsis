// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Frames;

/// <summary>
/// The axis remap between the corpus scene frame (Unity Transform, y-up, metres) and
/// <see cref="BodyFixedFrame"/>'s body-fixed frame (Z-polar, lon = atan2(Y, X)).
///
/// <b>Why a separate type exists at all.</b> Three frames are in play and getting this wrong is
/// the single most likely way the facility-geometry feature ships broken:
/// <list type="bullet">
/// <item>Corpus scene frame: Unity Transform, y-up, metres.</item>
/// <item>Corpus site placement: y-polar, longitude atan2(z, x) — <b>provisional</b>,
/// per umbrella decision 10 (docs/17's coordinate findings are treated as unverified).</item>
/// <item><see cref="BodyFixedFrame"/>: Z-polar, longitude atan2(Y, X) — authoritative, our code.</item>
/// <item>sim → Unity display: Vector3(X, Z, Y) — authoritative, our code.</item>
/// </list>
///
/// The remap from corpus scene position to sim body-fixed is (x, y, z) → (X, Y, Z) = (x, z, y).
/// Composing that with the display swap (X, Z, Y) gives (x, y, z) — the identity — which is
/// testable without any document.
///
/// The geodetic reading (§3.2) is <b>provisional</b>: the axis convention is y-polar in the corpus
/// but the coordinate findings are unverified. 036c re-measures them.
/// </summary>
public static class CorpusFrame
{
    /// <summary>
    /// Corpus scene position → sim body-fixed.
    /// (x, y, z) → (X, Y, Z) = (x, z, y): corpus y-up becomes sim Z-up.
    /// </summary>
    public static Vec3 ToBodyFixed(double x, double y, double z) => new(x, z, y);

    /// <summary>
    /// Sim body-fixed → corpus scene position. Inverse of <see cref="ToBodyFixed"/>.
    /// (X, Y, Z) → (x, y, z) = (X, Z, Y).
    /// </summary>
    public static Vec3 FromBodyFixed(double bigX, double bigY, double bigZ) => new(bigX, bigZ, bigY);

    /// <summary>
    /// Composing the corpus→sim remap with the sim→display swap must give the identity.
    /// A corpus Transform position and a Unity display position are the same kind of quantity
    /// in the same orientation.
    /// </summary>
    public static (double X, double Y, double Z) RoundTripThroughDisplay(double x, double y, double z)
    {
        var bodyFixed = ToBodyFixed(x, y, z);
        // sim → display swap: Vector3(X, Z, Y)
        return (bodyFixed.X, bodyFixed.Z, bodyFixed.Y);
    }

    /// <summary>
    /// Corpus site direction vector → geodetic (lat, lon, alt) under docs/17 §3.2's convention.
    /// <b>Provisional:</b> the y-polar / atan2(z, x) convention is from docs/17 §3.2, which umbrella
    /// decision 10 treats as unverified. 036c re-measures.
    ///
    /// Written directly in corpus components — does NOT go through <see cref="ToBodyFixed"/>.
    /// Keeping the two apart is the point: the remap and the geodetic reading are independent.
    /// </summary>
    /// <param name="x">Corpus X component.</param>
    /// <param name="y">Corpus Y component (polar axis in the corpus convention).</param>
    /// <param name="z">Corpus Z component.</param>
    /// <param name="bodyRadiusMetres">The body's datum radius, for altitude computation.</param>
    public static (double LatitudeDegrees, double LongitudeDegrees, double AltitudeMetres)
        ToGeodetic(double x, double y, double z, double bodyRadiusMetres)
    {
        double r = System.Math.Sqrt(x * x + y * y + z * z);
        if (r < 1e-15)
            return (0.0, 0.0, -bodyRadiusMetres);

        double latRad = System.Math.Asin(System.Math.Clamp(y / r, -1.0, 1.0));
        double lonRad = System.Math.Atan2(z, x);
        double alt = r - bodyRadiusMetres;

        return (latRad * 180.0 / System.Math.PI, lonRad * 180.0 / System.Math.PI, alt);
    }

    /// <summary>
    /// Inverse of <see cref="ToGeodetic"/>: geodetic → direction vector in corpus components.
    /// </summary>
    public static (double X, double Y, double Z) FromGeodetic(
        double latitudeDegrees, double longitudeDegrees, double altitudeMetres, double bodyRadiusMetres)
    {
        double r = bodyRadiusMetres + altitudeMetres;
        double latRad = latitudeDegrees * System.Math.PI / 180.0;
        double lonRad = longitudeDegrees * System.Math.PI / 180.0;

        double cosLat = System.Math.Cos(latRad);
        double x = r * cosLat * System.Math.Cos(lonRad);
        double y = r * System.Math.Sin(latRad);
        double z = r * cosLat * System.Math.Sin(lonRad);

        return (x, y, z);
    }
}
