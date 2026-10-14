// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Tests;

public class SpaceBoundaryTests
{
    private const double Mu = 3.5316e12;
    private const double R = 600_000;

    [Fact]
    public void Airless_moon_uses_20km()
    {
        var moon = new BodyRecord(3, 6.5e10, 2e6, ParentId: 2, EquatorialRadius: 200_000);
        Assert.Null(moon.AtmosphereTopAltitude);
        Assert.Equal(SpaceBoundary.AirlessMoonAltitudeMetres, SpaceBoundary.AltitudeMetres(moon));
    }

    [Fact]
    public void Home_body_keeps_70km_even_when_it_has_a_star_parent()
    {
        // Stock home body: parent = the star, no atmTop emitted yet. Must not
        // inherit the 20 km moon line just because ParentId is set.
        var home = new BodyRecord(5, Mu, 8.4e7, ParentId: 1, EquatorialRadius: R);
        Assert.Null(home.AtmosphereTopAltitude);
        Assert.Equal(SpaceBoundary.DefaultAltitudeMetres, SpaceBoundary.AltitudeMetres(home));
        Assert.True(
            SpaceBoundary.UseRadialCameraUp(home, CircularAround(home, R + 25_000), false),
            "25 km on the home body is still below the 70 km line");
        Assert.False(
            SpaceBoundary.UseRadialCameraUp(home, CircularAround(home, R + 200_000), false),
            "200 km circular is a stable home-body orbit");
    }

    [Fact]
    public void Airless_planet_keeps_70km()
    {
        var planet = new BodyRecord(2, Mu, 8.4e7, ParentId: null, EquatorialRadius: R);
        Assert.Equal(SpaceBoundary.DefaultAltitudeMetres, SpaceBoundary.AltitudeMetres(planet));
    }

    [Fact]
    public void Airless_moon_switches_at_20km_not_70km()
    {
        var moon = new BodyRecord(3, 6.5e10, 2e6, ParentId: 2, EquatorialRadius: 200_000);
        var high = CircularAround(moon, 200_000 + 25_000);
        var low = CircularAround(moon, 200_000 + 10_000);
        Assert.False(SpaceBoundary.UseRadialCameraUp(moon, high, landedOrCrashed: false));
        Assert.True(SpaceBoundary.UseRadialCameraUp(moon, low, landedOrCrashed: false));
    }

    [Fact]
    public void Atmosphere_top_overrides_the_default()
    {
        var body = new BodyRecord(5, Mu, 8.4e7, null, EquatorialRadius: R)
        {
            AtmosphereTopAltitude = 50_000,
        };
        Assert.Equal(50_000, SpaceBoundary.AltitudeMetres(body));
    }

    [Fact]
    public void Atmosphere_top_wins_on_a_moon_sized_body()
    {
        // Ocean moon: smaller than the home body, but atmTop is the space line.
        var moon = new BodyRecord(12, 2e11, 3e6, ParentId: 11, EquatorialRadius: 200_000)
        {
            AtmosphereTopAltitude = 50_000,
        };
        Assert.Equal(50_000, SpaceBoundary.AltitudeMetres(moon));
        Assert.True(SpaceBoundary.UseRadialCameraUp(moon, CircularAround(moon, 200_000 + 40_000), false));
        Assert.False(SpaceBoundary.UseRadialCameraUp(moon, CircularAround(moon, 200_000 + 60_000), false));
    }

    [Fact]
    public void Circular_orbit_above_space_does_not_use_radial_up()
    {
        var body = Home();
        var rel = Circular(R + 200_000);
        Assert.False(SpaceBoundary.UseRadialCameraUp(body, rel, landedOrCrashed: false));
    }

    [Fact]
    public void Suborbital_periapsis_uses_radial_up()
    {
        var body = Home();
        var rel = Circular(R + 40_000);
        Assert.True(SpaceBoundary.UseRadialCameraUp(body, rel, landedOrCrashed: false));
    }

    [Fact]
    public void Body_with_lower_space_line_switches_sooner()
    {
        var body = Home() with { AtmosphereTopAltitude = 50_000 };
        var sixty = Circular(R + 60_000);
        var forty = Circular(R + 40_000);
        Assert.False(SpaceBoundary.UseRadialCameraUp(body, sixty, landedOrCrashed: false));
        Assert.True(SpaceBoundary.UseRadialCameraUp(body, forty, landedOrCrashed: false));
    }

    [Fact]
    public void Landed_uses_radial_up_even_on_a_space_orbit_state()
    {
        var body = Home();
        var rel = Circular(R + 200_000);
        Assert.True(SpaceBoundary.UseRadialCameraUp(body, rel, landedOrCrashed: true));
    }

    [Fact]
    public void Radial_loft_below_space_uses_radial_up()
    {
        var body = Home();
        var pos = new Vec3(R + 10_000, 0, 0);
        var rel = new StateVector(pos, -pos.Normalized * 50);
        Assert.True(SpaceBoundary.UseRadialCameraUp(body, rel, landedOrCrashed: false));
    }

    [Fact]
    public void Catalogue_atmTop_is_copied_onto_the_body()
    {
        var cat = Periapsis.Sim.Config.BodyCatalogueConfig.Parse("""
            BODY
            {
            	id = 2
            	mu = 3.5316e12
            	radius = 600000
            	soi = 84159286
            	parent = 0
            	atmRho0 = 1.225
            	atmScaleHeight = 5000
            	atmTop = 70000
            }
            """);
        Assert.Equal(70_000, cat[2].AtmosphereTopAltitude);
        Assert.Equal(70_000, SpaceBoundary.AltitudeMetres(cat[2]));
    }

    private static BodyRecord Home() =>
        new(2, Mu, 8.4e7, null, EquatorialRadius: R);

    private static StateVector Circular(double radius) => CircularAround(Home(), radius);

    private static StateVector CircularAround(BodyRecord body, double radius)
    {
        var speed = System.Math.Sqrt(body.Mu / radius);
        return new StateVector(new Vec3(radius, 0, 0), new Vec3(0, speed, 0));
    }
}
