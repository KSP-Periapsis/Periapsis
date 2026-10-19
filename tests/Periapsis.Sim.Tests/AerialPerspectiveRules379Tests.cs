// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 379: the haze's strength is one constant (2/3), and the fade toward space acts on the drawn opacity so a climb thins the haze steadily instead of holding the ceiling and then clearing.</summary>
public class AerialPerspectiveRules379Tests
{
    private static BodyAtmosphereVisual Home() => BodyAtmosphereVisual.Create(0, 0, 0, 70_000.0);

    private static double Drawn(double altitude, double sinElevation, double distance)
    {
        var tau = AerialPerspectiveRules.OpticalDepth(AerialPerspectiveRules.SeaLevelExtinction(Home()), AerialPerspectiveRules.ScaleHeight(Home()), altitude, sinElevation, distance);
        return AerialPerspectiveRules.Drawn(tau, altitude, Home().OuterAltitudeMetres);
    }

    [Fact]
    public void Strength_is_two_thirds_and_scales_the_ceiling()
    {
        Assert.Equal(2.0 / 3.0, AerialPerspectiveRules.Strength, 12);
        Assert.Equal(AerialPerspectiveRules.Strength, AerialPerspectiveRules.Weight(0.0, 70_000.0), 12);
        // A far level view at the ground: the old 0.65 at 40 km is now two thirds of it, and the ceiling is 0.7 * 2/3.
        Assert.InRange(Drawn(0.0, 0.0, 40_000.0), 0.4300, 0.4320);
        Assert.Equal(AerialPerspectiveRules.MaxOpacity * AerialPerspectiveRules.Strength, Drawn(0.0, 0.0, 1.0e6), 9);
    }

    [Fact]
    public void Weight_is_zero_at_the_top_of_the_air_and_beyond()
    {
        Assert.Equal(0.0, AerialPerspectiveRules.Weight(70_000.0, 70_000.0), 12);
        Assert.Equal(0.0, AerialPerspectiveRules.Weight(500_000.0, 70_000.0), 12);
        Assert.Equal(0.0, AerialPerspectiveRules.Drawn(10.0, 120_000.0, 70_000.0), 12);
    }

    [Fact]
    public void A_climb_looking_at_ground_40_km_away_thins_the_haze_monotonically_and_without_a_step()
    {
        var previous = double.MaxValue;
        var biggestStep = 0.0;
        var last = 0.0;
        for (var altitude = 0.0; altitude <= 80_000.0; altitude += 500.0)
        {
            // The ground point 40 km along the surface: elevation angle from the height (flat approximation).
            var distance = System.Math.Sqrt(40_000.0 * 40_000.0 + altitude * altitude);
            var drawn = Drawn(altitude, -altitude / distance, distance);
            Assert.True(drawn <= previous + 1e-9, $"haze rose at {altitude} m");
            if (altitude > 0.0)
                biggestStep = System.Math.Max(biggestStep, System.Math.Abs(drawn - last));
            previous = drawn;
            last = drawn;
        }
        // No 500 m of climb changes the drawn opacity by more than 1.5 %.
        Assert.True(biggestStep < 0.015, $"largest step {biggestStep}");
        Assert.Equal(0.0, last, 12);
    }
}
