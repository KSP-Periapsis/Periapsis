using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Verifies the solar-system.cfg scaled values produce correct orbital periods.
/// 1:10 spatial scale with √10 time compression (μ ×10).
/// </summary>
public class SolarSystemScaleTests
{
    private const double Sqrt10 = 3.16227766016837933;

    private static BodyCatalogue LoadSolarSystem()
    {
        var path = Path.Combine(FindContentRoot(), "solar-system.cfg");
        return BodyCatalogueConfig.Parse(File.ReadAllText(path));
    }

    private static string FindContentRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir != null)
        {
            var candidate = Path.Combine(dir, "content");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "solar-system.cfg")))
                return candidate;
            dir = Path.GetDirectoryName(dir);
        }
        throw new DirectoryNotFoundException("Could not find content/ directory with solar-system.cfg");
    }

    [Fact]
    public void Earth_orbital_period_is_116_days()
    {
        var cat = LoadSolarSystem();
        var earth = cat[2];
        var sun = cat[1];

        // Real Earth period / √10 ≈ 365.25 / 3.162 ≈ 115.5 days
        var expectedDays = 365.25 / Sqrt10;
        var T = TwoBody.Period(sun.Mu, earth.Ephemeris!.Value.Elements.SemiMajorAxis);
        var actualDays = T / 86400.0;

        Assert.Equal(expectedDays, actualDays, precision: 0);
    }

    [Fact]
    public void Sun_has_no_rotation()
    {
        var cat = LoadSolarSystem();
        var sun = cat[1];

        Assert.Null(sun.RotationPeriod);
    }

    [Fact]
    public void Earth_rotation_period_is_7_6_hours()
    {
        var cat = LoadSolarSystem();
        var earth = cat[2];

        // Real Earth rotation / √10 ≈ 23.93 / 3.162 ≈ 7.57 hours
        var expectedHours = 23.93 / Sqrt10;
        var actualHours = earth.RotationPeriod!.Value / 3600.0;

        Assert.Equal(expectedHours, actualHours, precision: 1);
    }

    [Fact]
    public void Moon_orbital_period_matches_scaled_real_value()
    {
        var cat = LoadSolarSystem();
        var moon = cat[3];
        var earth = cat[2];

        // Real Moon period ≈ 27.32 days, scaled by √10
        var expectedHours = (27.32 * 24) / Sqrt10;
        var T = TwoBody.Period(earth.Mu, moon.Ephemeris!.Value.Elements.SemiMajorAxis);
        var actualHours = T / 3600.0;

        // Allow 1% tolerance
        var relativeError = System.Math.Abs(actualHours - expectedHours) / expectedHours;
        Assert.True(relativeError < 0.01, $"Moon period {actualHours:F1}h vs expected {expectedHours:F1}h (error {relativeError:P1})");
    }

    [Fact]
    public void Earth_returns_to_start_after_one_orbit()
    {
        var cat = LoadSolarSystem();
        var bodies = cat.ToList();
        var positions = BodyPropagator.ComputePositions(bodies, 0);

        var sun = cat[1];
        var earth = cat[2];
        var T = TwoBody.Period(sun.Mu, earth.Ephemeris!.Value.Elements.SemiMajorAxis);

        var positionsAfterOrbit = BodyPropagator.ComputePositions(bodies, T);

        var startPos = positions[2];
        var endPos = positionsAfterOrbit[2];

        var drift = (endPos - startPos).Magnitude;
        Assert.True(drift < 1.0, $"Earth drifted {drift:E3} m after one orbit (expected < 1 m)");
    }

    [Fact]
    public void Earth_at_quarter_orbit_maintains_distance_from_sun()
    {
        var cat = LoadSolarSystem();
        var bodies = cat.ToList();

        var sun = cat[1];
        var earth = cat[2];
        var T = TwoBody.Period(sun.Mu, earth.Ephemeris!.Value.Elements.SemiMajorAxis);
        var quarterT = T / 4;

        var positions = BodyPropagator.ComputePositions(bodies, quarterT);
        var earthPos = positions[2];

        // At T/4, Earth should be ~1 SMA from Sun (circular orbit maintains distance)
        var sma = earth.Ephemeris!.Value.Elements.SemiMajorAxis;
        var distFromSun = earthPos.Magnitude;
        var relativeError = System.Math.Abs(distFromSun - sma) / sma;
        Assert.True(relativeError < 0.001, $"Earth-Sun distance {distFromSun:E6} vs SMA {sma:E6} (error {relativeError:P2})");
    }

    [Fact]
    public void SimDt_252_gives_eleven_min_per_Earth_orbit()
    {
        var cat = LoadSolarSystem();
        var sun = cat[1];
        var earth = cat[2];
        var T = TwoBody.Period(sun.Mu, earth.Ephemeris!.Value.Elements.SemiMajorAxis);

        // At simDt=252, 60fps, 1 step/frame:
        // sim-sec per real second = 60 × 1 × 252 = 15,120
        var simPerSec = 60.0 * 1 * 252;
        var realSecondsPerOrbit = T / simPerSec;
        var realMinutesPerOrbit = realSecondsPerOrbit / 60.0;

        // Should be roughly 11 minutes
        Assert.True(realMinutesPerOrbit > 9 && realMinutesPerOrbit < 13,
            $"Earth orbit takes {realMinutesPerOrbit:F1} real minutes at simDt=252 (expected ~11)");
    }
}
