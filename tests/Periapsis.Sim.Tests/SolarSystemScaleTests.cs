// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Verifies the solar-system.cfg scaled values produce correct orbital periods.
/// 1:10 spatial scale with √10 time compression (μ ÷100 — see content/solar-system.cfg
/// for the derivation). These period assertions are scale-invariant under that transform,
/// so they hold whether the underlying sma/radius/soi are real or 1:10-scaled.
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

    /// <summary>
    /// Checks each body's position (relative to its own parent, via the real
    /// BodyPropagator.ComputePositions parent-chain walk — not just TwoBody in isolation)
    /// at t=0, T/4, and T/2 against independently-derived Kepler predictions:
    ///   t=0 (mna=0): periapsis, distance = a(1-e).
    ///   t=T/2 (M=π): apoapsis, distance = a(1+e), exactly opposite periapsis through the
    ///     focus — this holds for ANY eccentricity, not just near-circular orbits.
    ///   t=T/4 (M=π/2): radius and swept angle (true anomaly) from a Kepler solver written
    ///     fresh in this test, independent of TwoBody.SolveKeplerElliptical — a bug shared
    ///     by both implementations is the only way this could pass while the sim is wrong.
    /// </summary>
    [Theory]
    [InlineData(2, 1, "Earth")]
    [InlineData(3, 2, "Moon")]
    public void Body_position_at_quarter_and_half_orbit_matches_kepler_prediction(
        int bodyId, int parentId, string label)
    {
        var cat = LoadSolarSystem();
        var bodies = cat.ToList();
        var body = cat[bodyId];
        var parent = cat[parentId];
        var elements = body.Ephemeris!.Value.Elements;
        var e = elements.Eccentricity;
        var a = elements.SemiMajorAxis;
        var T = TwoBody.Period(parent.Mu, a);
        var t0 = elements.Epoch;

        Vec3 RelativePosition(double t)
        {
            var positions = BodyPropagator.ComputePositions(bodies, t);
            return positions[bodyId] - positions[parentId];
        }

        var pos0 = RelativePosition(t0);
        var posQuarter = RelativePosition(t0 + T / 4.0);
        var posHalf = RelativePosition(t0 + T / 2.0);

        // t = 0 (mna = 0 in the cfg): periapsis.
        AssertRelativeError(a * (1 - e), pos0.Magnitude, 1e-6, $"{label}: periapsis distance");

        // t = T/2 (M = π): apoapsis, exactly opposite periapsis through the focus.
        AssertRelativeError(a * (1 + e), posHalf.Magnitude, 1e-6, $"{label}: apoapsis distance");

        var cosHalf = Vec3.Dot(pos0, posHalf) / (pos0.Magnitude * posHalf.Magnitude);
        Assert.True(cosHalf < -0.9999,
            $"{label}: position at T/2 should point opposite periapsis (cos≈-1), got cos={cosHalf:F6}");

        // t = T/4 (M = π/2).
        var (eccentricAnomaly, trueAnomaly) = SolveKeplerIndependently(System.Math.PI / 2.0, e);
        var rQuarterExpected = a * (1 - e * System.Math.Cos(eccentricAnomaly));
        AssertRelativeError(rQuarterExpected, posQuarter.Magnitude, 1e-6, $"{label}: quarter-orbit radius");

        var cosQuarter = Vec3.Dot(pos0, posQuarter) / (pos0.Magnitude * posQuarter.Magnitude);
        var angleQuarter = System.Math.Acos(System.Math.Clamp(cosQuarter, -1.0, 1.0));
        AssertRelativeError(trueAnomaly, angleQuarter, 1e-4, $"{label}: angle swept by T/4 (true anomaly)");
    }

    private static void AssertRelativeError(double expected, double actual, double tolerance, string what)
    {
        var relError = System.Math.Abs(actual - expected) / System.Math.Abs(expected);
        Assert.True(relError < tolerance,
            $"{what}: expected {expected:E6}, got {actual:E6} (relative error {relError:E3}, tolerance {tolerance:E3})");
    }

    /// <summary>
    /// Newton-Raphson Kepler solver + true-anomaly conversion, written independently of
    /// TwoBody.SolveKeplerElliptical so this test isn't just checking that solver against
    /// itself.
    /// </summary>
    private static (double EccentricAnomaly, double TrueAnomaly) SolveKeplerIndependently(
        double meanAnomaly, double e)
    {
        var E = meanAnomaly;
        for (var i = 0; i < 100; i++)
        {
            var f = E - e * System.Math.Sin(E) - meanAnomaly;
            var fPrime = 1 - e * System.Math.Cos(E);
            var delta = f / fPrime;
            E -= delta;
            if (System.Math.Abs(delta) < 1e-14) break;
        }

        var nu = 2.0 * System.Math.Atan2(
            System.Math.Sqrt(1 + e) * System.Math.Sin(E / 2.0),
            System.Math.Sqrt(1 - e) * System.Math.Cos(E / 2.0));
        return (E, nu);
    }
}
