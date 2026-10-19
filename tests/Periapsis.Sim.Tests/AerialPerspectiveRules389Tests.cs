// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Presentation;
using SysMath = System.Math;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 389: haze from the air a view ray really crosses (clipped to the air shell), so a planet seen from space keeps its haze.</summary>
public class AerialPerspectiveRules389Tests
{
    private const double R = 600_000.0, Top = 70_000.0;

    private static BodyAtmosphereVisual Home() => BodyAtmosphereVisual.Create(0, 0, 0, Top);

    private static double Tau(double altitude, double cosToUp, double distance) =>
        AerialPerspectiveRules.AirPathOpticalDepth(AerialPerspectiveRules.SeaLevelExtinction(Home()), AerialPerspectiveRules.ScaleHeight(Home()), R, Top, altitude, cosToUp, distance);

    [Fact]
    public void From_the_ground_it_agrees_with_the_flat_formula_for_a_short_ray()
    {
        var flat = AerialPerspectiveRules.OpticalDepth(AerialPerspectiveRules.SeaLevelExtinction(Home()), AerialPerspectiveRules.ScaleHeight(Home()), 100.0, -0.3, 3_000.0);
        Assert.Equal(flat, Tau(100.0, -0.3, 3_000.0), 3);
    }

    [Fact]
    public void Straight_down_from_space_crosses_the_whole_column_and_does_not_depend_on_the_height()
    {
        var k0 = AerialPerspectiveRules.SeaLevelExtinction(Home());
        var h = AerialPerspectiveRules.ScaleHeight(Home());
        // The vertical column to the ground: k0 * H * (1 - exp(-top / H)).
        var column = k0 * h * (1.0 - SysMath.Exp(-Top / h));
        Assert.Equal(column, Tau(150_000.0, -1.0, 150_000.0), 4);
        Assert.Equal(column, Tau(500_000.0, -1.0, 500_000.0), 4);
        Assert.True(column > 0.1);
    }

    [Fact]
    public void A_ray_that_misses_the_air_or_leaves_it_has_no_haze()
    {
        Assert.Equal(0.0, Tau(500_000.0, 0.0, 1.0e6), 12); // tangent far above the shell
        Assert.Equal(0.0, Tau(500_000.0, 1.0, 1.0e6), 12); // looking away
        Assert.Equal(0.0, Tau(500_000.0, -1.0, 400_000.0), 12); // ends before the shell
    }

    [Fact]
    public void Looking_at_the_limb_is_thicker_than_straight_down()
    {
        // From 500 km, a ray at the horizon-ish angle that grazes the surface 'sees' much more air than the nadir.
        var horizon = SysMath.Acos(R / (R + 500_000.0)); // angle below the horizontal of the true horizon
        var cos = -SysMath.Sin(horizon); // cosine to the up of a ray at the true horizon
        var d = SysMath.Sqrt((R + 500_000.0) * (R + 500_000.0) - R * R); // horizon distance
        Assert.True(Tau(500_000.0, cos, d) > 3.0 * Tau(500_000.0, -1.0, 500_000.0));
    }

    [Fact]
    public void A_climb_looking_at_the_ground_below_has_no_step_and_never_clears()
    {
        // The camera climbs from the ground to 800 km looking at the ground 40 km along the surface (flat-ish geometry: a point on the sphere).
        var angle = 40_000.0 / R;
        var previous = -1.0;
        var biggestStep = 0.0;
        for (var altitude = 10.0; altitude <= 800_000.0; altitude *= 1.02)
        {
            var rc = R + altitude;
            // Surface point at the angle from the camera's nadir; ray from the camera to it.
            var px = R * SysMath.Sin(angle);
            var py = R * SysMath.Cos(angle);
            var dx = px;
            var dy = py - rc;
            var dist = SysMath.Sqrt(dx * dx + dy * dy);
            var drawn = AerialPerspectiveRules.Drawn(Tau(altitude, dy / dist, dist));
            if (previous >= 0.0)
                biggestStep = SysMath.Max(biggestStep, SysMath.Abs(drawn - previous));
            previous = drawn;
            if (altitude > 150_000.0)
                Assert.True(drawn > 0.02, $"cleared at {altitude} m: {drawn}");
        }
        Assert.True(biggestStep < 0.03, $"largest step between 2 % climbs {biggestStep}");
    }
}
