// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Tests for the plan 007 §2 surface query facade (sim/Bodies/SurfaceQuery.cs): gravity acceleration
/// (a thin delegation to PhysicsIntegrator.Acceleration) and ground radius (a thin delegation to
/// BodyElevationSampler with a documented bare-radius fallback).
/// </summary>
public class SurfaceQueryTests
{
    [Theory]
    [InlineData(1e14, 6.6e6, 0.0, 0.0)]
    [InlineData(1e14, 1e6, 2e6, 3e6)]
    [InlineData(3.5316e12, 600_000.0, 0.0, 0.0)]
    [InlineData(3.5316e12, -2e5, 5e5, 1e5)]
    public void GravityAcceleration_matches_PhysicsIntegrator_Acceleration_directly(
        double mu, double x, double y, double z)
    {
        var body = new BodyRecord(1, mu, 1e12, null);
        var position = new Vec3(x, y, z);

        var actual = SurfaceQuery.GravityAcceleration(body, position);
        var expected = PhysicsIntegrator.Acceleration(mu, position, Vec3.Zero);

        // SurfaceQuery.GravityAcceleration is a pure passthrough to the same call, so the results
        // should be bit-identical, not merely close.
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    public void GravityAcceleration_throws_when_mu_is_not_positive(double mu)
    {
        var body = new BodyRecord(1, mu, 1e12, null);

        Assert.Throws<ArgumentException>(() => SurfaceQuery.GravityAcceleration(body, new Vec3(1e6, 0, 0)));
    }

    private static HeightBinding MakeKerbinBinding(byte[] payload, int width, int height, double a, double b)
    {
        var map = new SceneMapAssetData("kerbin_height_new", "kerbin_height_new", width, height, 1, payload);
        return new HeightBinding(map, a, b);
    }

    [Fact]
    public void GroundRadius_returns_equatorial_radius_plus_elevation_when_body_has_a_binding()
    {
        const double equatorialRadius = 600_000.0;

        // Uniform payload (every texel = 64): since plan 008, BodyElevationSampler.SampleOne is a
        // Mitchell-Netravali bicubic weighted sum, not a single nearest-neighbour texel, so a
        // non-uniform fixture's exact sampled value depends on filter internals this test doesn't
        // want to pin down. A constant-value map sidesteps that entirely — partition of unity
        // guarantees the bicubic filter returns the same value as nearest-neighbour would have,
        // exactly, regardless of map size or the lat/lon queried. This test only cares that
        // GroundRadius correctly adds whatever the sampler reports onto the equatorial radius.
        var payload = new byte[] { 64, 64, 64, 64 };
        var binding = MakeKerbinBinding(payload, width: 2, height: 2, a: 1000.0, b: 0.0);
        var sampler = BodyElevationSampler.BuildFromBindings(new[] { binding });

        // Body id 5 = Kerbin, bound to "kerbin_height_new" in BodyElevationSampler.BodyMapNames.
        var body = new BodyRecord(5, 1e14, 1e12, null, EquatorialRadius: equatorialRadius);

        var groundRadius = SurfaceQuery.GroundRadius(body, sampler, latitudeRadians: 0, longitudeRadians: 0);

        var expectedElevation = 64 / 255.0 * 1000.0;
        Assert.Equal(equatorialRadius + expectedElevation, groundRadius, 6);
    }

    [Fact]
    public void GroundRadius_falls_back_to_bare_equatorial_radius_when_body_has_no_binding()
    {
        const double equatorialRadius = 700_000.0;

        var payload = new byte[] { 0, 255, 128, 64 };
        var binding = MakeKerbinBinding(payload, width: 2, height: 2, a: 1000.0, b: 0.0);
        // Sampler only has Kerbin's (id 5) binding.
        var sampler = BodyElevationSampler.BuildFromBindings(new[] { binding });

        // Body id 4 = Gilly, which has no _Height instance at all (docs/14 §7.14.5 /
        // BodyElevationSampler.BodyMapNames) -- distinct from "known body, missing binding".
        var body = new BodyRecord(4, 1e14, 1e12, null, EquatorialRadius: equatorialRadius);

        var groundRadius = SurfaceQuery.GroundRadius(body, sampler, latitudeRadians: 0.3, longitudeRadians: -1.2);

        Assert.Equal(equatorialRadius, groundRadius);
    }

    [Fact]
    public void GroundRadius_throws_when_equatorial_radius_is_null()
    {
        var sampler = BodyElevationSampler.BuildFromBindings(Array.Empty<HeightBinding>());
        var body = new BodyRecord(5, 1e14, 1e12, null); // EquatorialRadius defaults to null

        Assert.Throws<ArgumentException>(() => SurfaceQuery.GroundRadius(body, sampler, 0, 0));
    }

    [Fact]
    public void GroundRadius_throws_when_equatorial_radius_is_not_positive()
    {
        var sampler = BodyElevationSampler.BuildFromBindings(Array.Empty<HeightBinding>());
        var body = new BodyRecord(5, 1e14, 1e12, null, EquatorialRadius: 0.0);

        Assert.Throws<ArgumentException>(() => SurfaceQuery.GroundRadius(body, sampler, 0, 0));
    }

    [Fact]
    public void ContactRadius_uses_ground_when_elevation_is_positive()
    {
        const double R = 600_000.0;
        var payload = new byte[] { 200, 200, 200, 200 };
        var binding = MakeKerbinBinding(payload, 2, 2, a: 1000.0, b: 0.0);
        var sampler = BodyElevationSampler.BuildFromBindings(new[] { binding });
        var body = new BodyRecord(5, 1e14, 1e12, null, EquatorialRadius: R);

        var contact = SurfaceQuery.ContactRadius(body, sampler, 0, 0);
        var ground = SurfaceQuery.GroundRadius(body, sampler, 0, 0);
        Assert.True(ground > R);
        Assert.Equal(ground, contact, 6);
    }

    [Fact]
    public void ContactRadius_uses_sea_level_when_elevation_is_negative()
    {
        const double R = 600_000.0;
        // texel 0, B = -1500 → elevation -1500 (seabed). Contact must be R, not R-1500.
        var payload = new byte[] { 0, 0, 0, 0 };
        var binding = MakeKerbinBinding(payload, 2, 2, a: 5000.0, b: -1500.0);
        var sampler = BodyElevationSampler.BuildFromBindings(new[] { binding });
        var body = new BodyRecord(5, 1e14, 1e12, null, EquatorialRadius: R);

        var ground = SurfaceQuery.GroundRadius(body, sampler, 0, 0);
        var contact = SurfaceQuery.ContactRadius(body, sampler, 0, 0);
        Assert.True(ground < R);
        Assert.Equal(R, contact, 6);
    }

    [Fact]
    public void ContactRadius_without_sampler_is_equatorial_radius()
    {
        const double R = 600_000.0;
        var body = new BodyRecord(5, 1e14, 1e12, null, EquatorialRadius: R);
        Assert.Equal(R, SurfaceQuery.ContactRadius(body, null, 0, 0), 6);
    }

    // ── Surface Normal Tests (plan 039a) ────────────────────────────────────

    [Fact]
    public void SurfaceNormal_returns_unit_vector_on_flat_plane()
    {
        // Uniform elevation (constant heightfield): normal should be unit length.
        const double equatorialRadius = 600_000.0;
        var payload = new byte[] { 128, 128, 128, 128 };
        var binding = MakeKerbinBinding(payload, width: 2, height: 2, a: 1000.0, b: 0.0);
        var sampler = BodyElevationSampler.BuildFromBindings(new[] { binding });
        var body = new BodyRecord(5, 1e14, 1e12, null, EquatorialRadius: equatorialRadius);

        // At the equator, longitude 0.
        var normal = SurfaceQuery.SurfaceNormal(body, sampler, latitudeRadians: 0, longitudeRadians: 0);

        // The normal should be a unit vector (required for physics calculations).
        Assert.Equal(1.0, normal.Magnitude, 6);
    }

    [Fact]
    public void SurfaceNormal_returns_unit_vector()
    {
        const double R = 600_000.0;
        var payload = new byte[] { 200, 50, 150, 100 };
        var binding = MakeKerbinBinding(payload, 2, 2, a: 2000.0, b: 0.0);
        var sampler = BodyElevationSampler.BuildFromBindings(new[] { binding });
        var body = new BodyRecord(5, 1e14, 1e12, null, EquatorialRadius: R);

        var normal = SurfaceQuery.SurfaceNormal(body, sampler, 0, 0);

        // Normal must be normalized.
        Assert.Equal(1.0, normal.Magnitude, 6);
    }

    /// <summary>
    /// A flat heightfield's normal must be (near-)purely radial; a heightfield with a real elevation
    /// gradient must not be. This is the "known-flat vs. known-sloped" check plan 039a's task doc asks
    /// for — a linear byte ramp across many texels rather than the 2×2 fixtures above, because
    /// <see cref="BodyElevationSampler"/>'s bicubic filter (plan 008) only converges to the true local
    /// gradient a few texels away from the ramp's wrap-around discontinuity. No specific slope angle
    /// is asserted (the bicubic kernel's exact response isn't pinned down elsewhere either — see the
    /// comment on <c>GroundRadius_returns_equatorial_radius_plus_elevation_when_body_has_a_binding</c>
    /// above); this only asserts that the sloped case's normal tilts measurably away from radial while
    /// the flat case's does not.
    /// </summary>
    [Fact]
    public void SurfaceNormal_deviates_from_radial_on_a_real_slope_but_not_on_flat_ground()
    {
        const double equatorialRadius = 600_000.0;
        const int width = 64, height = 8;

        var flatPayload = new byte[width * height];
        for (var i = 0; i < flatPayload.Length; i++)
            flatPayload[i] = 128;
        var flatBinding = MakeKerbinBinding(flatPayload, width, height, a: 4000.0, b: 0.0);
        var flatSampler = BodyElevationSampler.BuildFromBindings(new[] { flatBinding });

        // Linear ramp in longitude (column index), away from the wrap-around seam at column 0/width-1.
        // Amplitude is deliberately unrealistic (not a real elevation range) so the resulting tilt is
        // unambiguously distinguishable from flat rather than resting near the noise floor. The naive
        // linear estimate (amplitude / (2*pi*R)) overstates the actual tilt measurably — the bicubic
        // filter (plan 008) has a lower effective gain than a pure linear ramp — so this asserts an
        // order-of-magnitude bound below (see the assertion), not the naive estimate itself.
        var rampAmplitude = 2_000_000.0;
        var rampPayload = new byte[width * height];
        for (var row = 0; row < height; row++)
            for (var col = 0; col < width; col++)
                rampPayload[row * width + col] = (byte)(col * 255 / (width - 1));
        var rampBinding = MakeKerbinBinding(rampPayload, width, height, a: rampAmplitude, b: 0.0);
        var rampSampler = BodyElevationSampler.BuildFromBindings(new[] { rampBinding });

        var body = new BodyRecord(5, 1e14, 1e12, null, EquatorialRadius: equatorialRadius);

        // Sample at longitude 0 (column width/2, comfortably clear of the seam at column 0).
        const double latitudeRadians = 0.0;
        const double longitudeRadians = 0.0;

        var flatNormal = SurfaceQuery.SurfaceNormal(body, flatSampler, latitudeRadians, longitudeRadians);
        var rampNormal = SurfaceQuery.SurfaceNormal(body, rampSampler, latitudeRadians, longitudeRadians);

        // Radial direction at (lat 0, lon 0) in the elevation convention (FromElevationSpherical) is +Y.
        var radial = new Vec3(0, 1, 0);

        var flatTangentialComponent = (flatNormal - radial * Vec3.Dot(flatNormal, radial)).Magnitude;
        var rampTangentialComponent = (rampNormal - radial * Vec3.Dot(rampNormal, radial)).Magnitude;

        Assert.True(flatTangentialComponent < 1e-6,
            $"Flat ground's normal should be purely radial; tangential component was {flatTangentialComponent}.");
        // Two orders of magnitude above the flat case's near-zero, and comfortably below 1 (a unit
        // vector's component can't exceed it) — this only needs to show the ramp is detected, not to
        // pin an exact slope angle.
        Assert.True(rampTangentialComponent > 0.05 && rampTangentialComponent < 1.0,
            $"A real elevation ramp should tilt the normal's tangential component well above the flat case's near-zero; got {rampTangentialComponent}.");
    }
}
