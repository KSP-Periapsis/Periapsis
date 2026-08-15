using Periapsis.Sim.Math;

namespace Periapsis.Sim.Frames;

/// <summary>
/// Pure spherical ↔ Cartesian conversion within a single body's <see cref="FrameId.BodyFixed"/> frame
/// (plan 007, Block S1). No <c>BodyRecord</c> dependency: radius is a plain parameter here, not looked
/// up from a body, so this is reusable for any sphere.
///
/// Longitude/latitude sign convention is fixed by <c>BodyElevationSampler.SampleOne</c>
/// (<c>data/Scene/BodyElevationSampler.cs</c>), which this class must agree with bit-for-bit:
/// <c>u = lon/(2π) + 0.5</c> wrapped to [0, 1), <c>v = 0.5 − lat/π</c> clamped to [0, 1]. That fixes
/// latitude to +π/2 at the north pole, −π/2 at the south pole (not wrapping), and longitude to wrap at
/// ±π. It does not fix which body-fixed Cartesian axis is "up" — that axis is this class's own choice.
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
}
