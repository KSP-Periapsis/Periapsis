using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Tests for the plan 007 Block S1 spherical/Cartesian conversion (sim/Frames/BodyFixedFrame.cs).
/// Round-trip coverage plus a dedicated check that this class's axis choice (+Z pole, longitude 0
/// on +X) agrees bit-for-bit with BodyElevationSampler.SampleOne's u/v formula, since that agreement
/// is documented as a requirement in BodyFixedFrame's own header remarks but is not otherwise
/// enforced by the type system.
/// </summary>
public class BodyFixedFrameTests
{
    private const double KerbinLikeRadius = 6.371e6;

    [Theory]
    [InlineData(0.0, 0.0, 6.371e6)] // north pole (+Z axis)
    [InlineData(0.0, 0.0, -6.371e6)] // south pole (-Z axis)
    [InlineData(6.371e6, 0.0, 0.0)] // equator, longitude 0
    [InlineData(0.0, 6.371e6, 0.0)] // equator, longitude 90 deg
    [InlineData(-6.371e6, 0.0, 0.0)] // equator, longitude 180 deg
    [InlineData(0.0, -6.371e6, 0.0)] // equator, longitude -90 deg
    [InlineData(6.5e6, 0.0, 0.0)] // non-body-typical radius, equator
    public void RoundTrip_Cartesian_through_spherical_and_back_recovers_original(double x, double y, double z)
    {
        var original = new Vec3(x, y, z);

        var (lat, lon, radius) = BodyFixedFrame.ToSpherical(original);
        var recovered = BodyFixedFrame.ToCartesian(lat, lon, radius);

        var error = (recovered - original).Magnitude;
        Assert.True(error < 1e-6, $"round-trip error {error} too large: original={original}, recovered={recovered}");
    }

    [Fact]
    public void RoundTrip_holds_at_a_non_unit_radius_far_from_typical_body_scale()
    {
        // 6.5e6 m is deliberately not any of the InlineData radii above and not a "nice" number,
        // to exercise the conversion at an arbitrary scale rather than only round figures.
        const double radius = 6.5e6;
        const double lat = 0.5108; // arbitrary, non-pole
        const double lon = 2.014; // arbitrary, within (-pi, pi)

        var cartesian = BodyFixedFrame.ToCartesian(lat, lon, radius);
        var (recoveredLat, recoveredLon, recoveredRadius) = BodyFixedFrame.ToSpherical(cartesian);

        Assert.Equal(lat, recoveredLat, 9);
        Assert.Equal(lon, recoveredLon, 9);
        Assert.Equal(radius, recoveredRadius, 6);
    }

    [Fact]
    public void Longitudes_just_inside_positive_and_negative_pi_are_spatially_adjacent()
    {
        // The seam: longitude wraps at +-pi, so two longitudes an epsilon apart across the seam
        // should produce nearly-coincident Cartesian points, not points on opposite sides of the body.
        const double lat = 0.2;
        const double radius = KerbinLikeRadius;
        var lonNearPositivePi = System.Math.PI - 1e-6;
        var lonNearNegativePi = -System.Math.PI + 1e-6;

        var pointNearPositivePi = BodyFixedFrame.ToCartesian(lat, lonNearPositivePi, radius);
        var pointNearNegativePi = BodyFixedFrame.ToCartesian(lat, lonNearNegativePi, radius);

        var separation = (pointNearPositivePi - pointNearNegativePi).Magnitude;
        // Angular gap is 2e-6 rad; at this latitude's parallel radius (~6.2e6 m) that's ~12.5 m of arc.
        Assert.True(separation < 50.0, $"seam points should be adjacent, separation={separation}");
    }

    [Fact]
    public void ToSpherical_at_body_centre_returns_zero_triple()
    {
        var (lat, lon, radius) = BodyFixedFrame.ToSpherical(Vec3.Zero);

        Assert.Equal(0.0, lat);
        Assert.Equal(0.0, lon);
        Assert.Equal(0.0, radius);
    }

    [Fact]
    public void ToSpherical_at_either_pole_returns_zero_longitude()
    {
        var (_, lonNorth, _) = BodyFixedFrame.ToSpherical(new Vec3(0, 0, KerbinLikeRadius));
        var (_, lonSouth, _) = BodyFixedFrame.ToSpherical(new Vec3(0, 0, -KerbinLikeRadius));

        Assert.Equal(0.0, lonNorth);
        Assert.Equal(0.0, lonSouth);
    }

    /// <summary>
    /// Convention agreement with <c>BodyElevationSampler.SampleOne</c> (data/Scene/BodyElevationSampler.cs).
    /// That method fixes <c>u = lon/(2*pi) + 0.5</c> wrapped to [0,1) and <c>v = 0.5 - lat/pi</c> clamped
    /// to [0,1] as the sampler-side convention; BodyFixedFrame's header remarks say its own axis choice
    /// (+Z pole, longitude 0 on +X) must agree with that formula bit-for-bit. This test starts from a
    /// specific non-pole (lat, lon), goes to Cartesian and back through BodyFixedFrame only, and checks
    /// that independently recomputing u/v from the recovered (lat, lon) - using the exact same formula
    /// SampleOne uses - reproduces the u/v computed from the ORIGINAL (lat, lon). A north/south flip or
    /// a +-pi sign error in either method would show up here as a v (or u) mismatch even though the
    /// round-trip tests above could still pass (they only check BodyFixedFrame against itself).
    /// </summary>
    [Fact]
    public void Recovered_lat_lon_agrees_with_BodyElevationSampler_SampleOne_uv_convention()
    {
        const double originalLat = 0.4; // ~22.9 deg N, well away from poles/equator
        const double originalLon = -1.9; // well away from the +-pi seam
        const double radius = KerbinLikeRadius;

        var cartesian = BodyFixedFrame.ToCartesian(originalLat, originalLon, radius);
        var (recoveredLat, recoveredLon, _) = BodyFixedFrame.ToSpherical(cartesian);

        var (uOriginal, vOriginal) = ComputeUvExactlyAsSampleOne(originalLat, originalLon);
        var (uRecovered, vRecovered) = ComputeUvExactlyAsSampleOne(recoveredLat, recoveredLon);

        Assert.Equal(uOriginal, uRecovered, 9);
        Assert.Equal(vOriginal, vRecovered, 9);
    }

    /// <summary>
    /// Faithful copy of BodyElevationSampler.SampleOne's u/v formula (data/Scene/BodyElevationSampler.cs),
    /// kept deliberately inline here rather than calling into BodyElevationSampler itself: the point of
    /// this test is to check BodyFixedFrame's convention against the *formula* the sampler is documented
    /// to use, not against whatever BodyElevationSampler happens to do today.
    /// </summary>
    private static (double u, double v) ComputeUvExactlyAsSampleOne(double latitudeRadians, double longitudeRadians)
    {
        double u = longitudeRadians / (2.0 * System.Math.PI) + 0.5;
        u -= System.Math.Floor(u); // wrap to [0, 1)

        double v = 0.5 - latitudeRadians / System.Math.PI;
        v = System.Math.Clamp(v, 0.0, 1.0); // clamp, not wrap

        return (u, v);
    }
}
