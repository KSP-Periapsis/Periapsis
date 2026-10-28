// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 327: the site's local solar time and the next morning, against facts known independently of the code (the sun is highest at noon, the day is a little longer than the rotation).</summary>
public class SolarTime327Tests
{
    // The star and spinning planet of SiteDaylightTests (rotation 21600 s, an orbital period of about 9.2e6 s, so a solar day of about 21651 s).
    private const string Text = """
        BODY
        {
            id = 1
            mu = 1.1723328e18
            radius = 261600000
            soi = 1e15
            parent = 0
        }
        BODY
        {
            id = 2
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 1
            sma = 13599840256
            ecc = 0.01
            inc = 0.5
            lpe = 10
            lan = 20
            mna = 3.14
            epoch = 0
            rotPeriod = 21600
            rotPhase = 1.0
        }
        """;

    private static IReadOnlyList<BodyRecord> Bodies() => BodyCatalogueConfig.Parse(Text).ToList();

    private const double Lon = -74.5577 * System.Math.PI / 180.0;

    [Fact]
    public void The_sun_is_highest_at_a_solar_time_of_noon()
    {
        var bodies = Bodies();
        var bestUt = 0.0;
        var best = -999.0;
        for (var ut = 1000.0; ut < 1000.0 + 21700.0; ut += 20.0)
        {
            var el = SiteDaylight.SunElevationDegrees(bodies, 2, 0.0, Lon, ut);
            if (el > best)
            {
                best = el;
                bestUt = ut;
            }
        }
        var fraction = SiteDaylight.SolarDayFraction(bodies, 2, Lon, bestUt);
        Assert.InRange(fraction, 0.49, 0.51);
    }

    [Fact]
    public void The_next_morning_is_after_now_within_a_day_and_the_sun_is_about_30_degrees_up_there()
    {
        var bodies = Bodies();
        foreach (var from in new[] { 0.0, 5000.0, 12345.0, 20000.0 })
        {
            var ut = SiteDaylight.NextUtWithSolarDayFraction(bodies, 2, Lon, from, 1.0 / 3.0);
            Assert.True(ut > from && ut - from <= 21700.0, $"from {from}: {ut}");
            Assert.InRange(SiteDaylight.SolarDayFraction(bodies, 2, Lon, ut), 0.3332, 0.3334);
            // Eight in the morning at the equator: the sun stands 360 * 2/24 = 30 degrees from the horizon (a 6-hour-before-noon quarter turn gives 90 - 60), and climbing.
            var el = SiteDaylight.SunElevationDegrees(bodies, 2, 0.0, Lon, ut);
            Assert.InRange(el, 27.0, 33.0);
            Assert.True(SiteDaylight.SunElevationDegrees(bodies, 2, 0.0, Lon, ut + 300.0) > el);
        }
    }

    [Fact]
    public void Consecutive_mornings_are_one_solar_day_apart_a_little_longer_than_the_rotation()
    {
        var bodies = Bodies();
        var first = SiteDaylight.NextUtWithSolarDayFraction(bodies, 2, Lon, 100.0, 0.25);
        var second = SiteDaylight.NextUtWithSolarDayFraction(bodies, 2, Lon, first, 0.25);
        Assert.InRange(second - first, 21600.0, 21700.0);
    }

    [Theory]
    [InlineData(0.0, "00:00")]
    [InlineData(0.25, "06:00")]
    [InlineData(0.5, "12:00")]
    [InlineData(0.52084, "12:30")]
    [InlineData(0.99999, "23:59")]
    [InlineData(1.25, "06:00")]
    public void The_clock_reads_a_24_hour_day(double fraction, string expected) =>
        Assert.Equal(expected, SiteDaylight.FormatSolarDayFraction(fraction));
}

/// <summary>Plan 327: a negative value that rounds to zero never prints a minus sign.</summary>
public class HudNegativeZero327Tests
{
    [Theory]
    [InlineData(-0.03, "0.0 m/s")]
    [InlineData(-0.049, "0.0 m/s")]
    [InlineData(0.0, "0.0 m/s")]
    [InlineData(-0.05, "-0.1 m/s")]
    [InlineData(-0.1, "-0.1 m/s")]
    [InlineData(-12.34, "-12.3 m/s")]
    [InlineData(-99.96, "-100.0 m/s")]
    [InlineData(-1850.4, "-1,850 m/s")]
    public void Speed_has_a_minus_only_from_the_first_non_zero_digit(double value, string expected) =>
        Assert.Equal(expected, Periapsis.Sim.Presentation.HudText.FormatSpeed(value));

    [Theory]
    [InlineData(-0.4, "0 m")]
    [InlineData(-0.5, "-1 m")]
    [InlineData(-3.2, "-3 m")]
    [InlineData(9_999_900.0, "9,999.9 km")]
    [InlineData(9_999_990.0, "10.00 Mm")]
    [InlineData(21_781_900.0, "21.78 Mm")]
    [InlineData(-16_000_000.0, "-16.00 Mm")]
    [InlineData(12_345_000_000.0, "12.35 Gm")]
    [InlineData(9_999_000_000.0, "9,999.00 Mm")]
    public void Distance_uses_Mm_from_10000_km_and_Gm_from_10000_Mm_plan707(double value, string expected) =>
        Assert.Equal(expected, Periapsis.Sim.Presentation.HudText.FormatDistance(value));
}
