// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using GVec = Periapsis.Data.Geometry.Vec3d;

namespace Periapsis.Sim.Frames;

/// <summary>
/// Where a placed surface object stands and which way it faces, in the body-fixed frame (plan 346, docs/17 §13). The rule is the one
/// the install's records are consistent with, checked against facts that do not come from it (docs/17 §13.4): the space centre's
/// stored heading turns the reference orientation to true north, and the Transform-placed objects' stored positions agree with the
/// drawn ground.
/// </summary>
/// <remarks>
/// <para><b>Reference orientation.</b> A direction-placed object is stood on the local vertical by the shortest rotation taking
/// the record's initial up (0, 1, 0) to the radial, in the scene's own y-up axes, and then turned by the record's final angle about the
/// radial (positive turns local +Z toward local +X, as the scene's rotations do). The scene's axes map to body-fixed as (x, y, z) →
/// (x, z, y), a reflection, so the result is again a <see cref="SpaceCentreSiteFrame"/> whose images of the local axes are not a
/// right-handed triple; that is the same handedness change facility models take.</para>
/// <para><b>Height.</b> The object stands on the drawn ground at its direction (the sampler, so the flattening under a site is
/// seen), plus the record's radial offset.</para>
/// </remarks>
public static class SurfaceObjectFrames
{
    /// <summary>The ground height in metres above the datum at an elevation-convention latitude and longitude, or null when the body has none.</summary>
    public delegate double? GroundHeight(double latitudeRadians, double longitudeRadians);

    /// <summary>
    /// The frame of a record on a body of the given datum radius, or null when the record has no place (no vector, no triple).
    /// </summary>
    /// <param name="record">The stored record.</param>
    /// <param name="bodyRadiusMetres">The body's datum radius.</param>
    /// <param name="ground">Ground height at a place, or null to stand on the datum.</param>
    /// <param name="originHeightMetres">When set, the height of the object's origin above the datum, instead of the ground's plus the record's offset.</param>
    public static SpaceCentreSiteFrame? Create(SurfaceObjectRecord record, double bodyRadiusMetres, GroundHeight? ground, double? originHeightMetres = null)
    {
        if (!TryGetCorpusDirection(record, out var dir))
            return null;
        var corpusUp = dir.Normalized();
        var bodyUp = ToBodyFixed(corpusUp);
        var (latitude, elevationLongitude) = ElevationLatLon(bodyUp);
        var height = ground?.Invoke(latitude, elevationLongitude) ?? 0.0;
        var origin = bodyUp * (bodyRadiusMetres + (originHeightMetres ?? height + record.RadialOffsetMetres));

        GVec x, y, z;
        if (record.Placement == SurfaceObjectPlacement.Transform || (record.Placement == SurfaceObjectPlacement.Geodetic && HasTransformPlace(record)))
        {
            // The stored Transform rotation (scene axes), kept as it is.
            var q = record.LocalRotation;
            (x, y, z) = (Rotate(q, new GVec(1, 0, 0)), Rotate(q, new GVec(0, 1, 0)), Rotate(q, new GVec(0, 0, 1)));
        }
        else if (record.Placement == SurfaceObjectPlacement.Geodetic)
        {
            // No stored heading: stand it level, +Z north, +X east (the space centre's own convention).
            var east = new GVec(-bodyUp.Y, bodyUp.X, 0).Normalized();
            var north = bodyUp.Cross(east);
            return SpaceCentreSiteFrame.FromBasis(origin, east, bodyUp, north);
        }
        else
        {
            var initialUp = new GVec(record.InitialUp.X, record.InitialUp.Y, record.InitialUp.Z).Normalized();
            if (initialUp.Length < 0.5)
                initialUp = new GVec(0, 1, 0);
            (x, y, z) = StandAndTurn(initialUp, corpusUp, record.FinalAngleDegrees);
        }
        return SpaceCentreSiteFrame.FromBasis(origin, ToBodyFixed(x), ToBodyFixed(y), ToBodyFixed(z));
    }

    /// <summary>The local axes (scene y-up numbers) of an object stood from <paramref name="initialUp"/> onto <paramref name="up"/> and turned about it.</summary>
    public static (GVec X, GVec Y, GVec Z) StandAndTurn(GVec initialUp, GVec up, double angleDegrees)
    {
        var axes = (X: new GVec(1, 0, 0), Y: new GVec(0, 1, 0), Z: new GVec(0, 0, 1));
        var (axis, angle) = FromTo(initialUp, up);
        var a = (X: RotateAbout(axis, angle, axes.X), Y: RotateAbout(axis, angle, axes.Y), Z: RotateAbout(axis, angle, axes.Z));
        var turn = angleDegrees * System.Math.PI / 180.0;
        return (RotateAbout(up, turn, a.X), RotateAbout(up, turn, a.Y), RotateAbout(up, turn, a.Z));
    }

    /// <summary>Scene (y-up) vector to body-fixed (z-up): (x, y, z) → (x, z, y).</summary>
    public static GVec ToBodyFixed(GVec scene) => new(scene.X, scene.Z, scene.Y);

    /// <summary>Latitude and the elevation-map longitude (<c>atan2(X, Y)</c> of the body-fixed point) of a body-fixed direction.</summary>
    public static (double Latitude, double ElevationLongitude) ElevationLatLon(GVec bodyFixed)
    {
        var r = bodyFixed.Length;
        return (System.Math.Asin(System.Math.Clamp(bodyFixed.Z / r, -1.0, 1.0)), System.Math.Atan2(bodyFixed.X, bodyFixed.Y));
    }

    private static bool HasTransformPlace(SurfaceObjectRecord r) =>
        r.LocalPosition.X * r.LocalPosition.X + r.LocalPosition.Y * r.LocalPosition.Y + r.LocalPosition.Z * r.LocalPosition.Z > 1.0e4;

    private static bool TryGetCorpusDirection(SurfaceObjectRecord r, out GVec dir)
    {
        dir = default;
        switch (r.Placement)
        {
            case SurfaceObjectPlacement.Transform:
                dir = new GVec(r.LocalPosition.X, r.LocalPosition.Y, r.LocalPosition.Z);
                return dir.Length > 0;
            case SurfaceObjectPlacement.DirectionVector:
                if (r.DirectionVector is not { } v)
                    return false;
                dir = new GVec(v.X, v.Y, v.Z);
                return dir.Length > 0;
            default:
                if (HasTransformPlace(r))
                {
                    dir = new GVec(r.LocalPosition.X, r.LocalPosition.Y, r.LocalPosition.Z);
                    return true;
                }
                if (r.Geodetic is not { } g)
                    return false;
                var lat = g.Latitude * System.Math.PI / 180.0;
                var lon = g.Longitude * System.Math.PI / 180.0;
                // Scene axes: y polar, longitude atan2(z, x) (docs/17 §3.2).
                dir = new GVec(System.Math.Cos(lat) * System.Math.Cos(lon), System.Math.Sin(lat), System.Math.Cos(lat) * System.Math.Sin(lon));
                return true;
        }
    }

    private static (GVec Axis, double Angle) FromTo(GVec a, GVec b)
    {
        var c = a.Cross(b);
        var s = c.Length;
        var d = System.Math.Clamp(a.Dot(b), -1.0, 1.0);
        if (s < 1e-12)
        {
            if (d > 0)
                return (new GVec(0, 0, 1), 0);
            // Antiparallel: any axis perpendicular to a.
            var p = System.Math.Abs(a.X) < 0.9 ? new GVec(1, 0, 0) : new GVec(0, 1, 0);
            return (a.Cross(p).Normalized(), System.Math.PI);
        }
        return (c * (1.0 / s), System.Math.Atan2(s, d));
    }

    /// <summary>Rodrigues rotation of <paramref name="v"/> by <paramref name="angle"/> radians about the unit <paramref name="axis"/>.</summary>
    private static GVec RotateAbout(GVec axis, double angle, GVec v)
    {
        var cos = System.Math.Cos(angle);
        var sin = System.Math.Sin(angle);
        return v * cos + axis.Cross(v) * sin + axis * (axis.Dot(v) * (1 - cos));
    }

    /// <summary>A unit quaternion (scene convention) applied to a vector.</summary>
    public static GVec Rotate(SceneQuaternion q, GVec v)
    {
        double x = q.X, y = q.Y, z = q.Z, w = q.W;
        var n = System.Math.Sqrt(x * x + y * y + z * z + w * w);
        if (n > 0)
        {
            x /= n; y /= n; z /= n; w /= n;
        }
        // v' = v + 2w (u × v) + 2 u × (u × v), u = (x, y, z)
        var u = new GVec(x, y, z);
        var t = u.Cross(v) * 2.0;
        return v + t * w + u.Cross(t);
    }
}
