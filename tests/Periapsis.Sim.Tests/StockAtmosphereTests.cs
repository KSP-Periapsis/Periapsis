// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Aero;
using Periapsis.Sim.Curves;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Tests for <see cref="StockAtmosphere"/> and <see cref="AtmosphereSource"/>. Fixtures are hand-built
/// from docs/16-atmosphere-data.md's published tables rather than read from the reference install —
/// the corpus-backed decode is covered by <c>Periapsis.Data.Tests.AtmosphereReaderTests</c>, and these
/// tests are about the physical model on top of it.
/// </summary>
public class StockAtmosphereTests
{
    private const double HomeBodyRadius = 600_000.0;

    /// <summary>The home body's decoded sea-level temperature, at the float precision it is stored in.</summary>
    private const double HomeSeaLevelTemperature = 288.15f;

    /// <summary>docs/16 §3.2's nine-keyframe home-body temperature curve, with its decoded tangents.</summary>
    private static IReadOnlyList<Keyframe> HomeTemperatureCurve() => new[]
    {
        Keyframe.Explicit(0f, 288.15f, 0f, -0.008125f),
        Keyframe.Explicit(8815.22f, 216.65f, -0.008096968f, 0f),
        Keyframe.Explicit(16050.39f, 216.65f, 0f, 0.001242164f),
        Keyframe.Explicit(25729.23f, 228.65f, 0.001237475f, 0.003464929f),
        Keyframe.Explicit(37879.44f, 270.65f, 0.00344855f, 0f),
        Keyframe.Explicit(41129.24f, 270.65f, 0f, -0.003444189f),
        Keyframe.Explicit(57440.13f, 214.65f, -0.003422425f, -0.002444589f),
        Keyframe.Explicit(68797.88f, 186.946f, -0.002433851f, 0f),
        Keyframe.Explicit(70000f, 186.946f, 0f, 0f),
    };

    private static StockAtmosphere HomeAtmosphere() => StockAtmosphere.Create(
        "Kerbin",
        seaLevelPressureKPa: 101.325,
        meanMolarMass: 0.0289644,
        adiabaticIndex: 1.4,
        temperatureCurve: HomeTemperatureCurve(),
        atmosphereDepthMetres: 70_000,
        bodyRadius: HomeBodyRadius);

    /// <summary>
    /// Sea-level density is the ideal gas law applied to three confirmed quantities, and the home body's
    /// result is the published ≈1.225 kg/m³.
    /// </summary>
    [Fact]
    public void SeaLevelDensity_IsIdealGasLawResult()
    {
        var atmosphere = HomeAtmosphere();

        var expected = 101.325 * 1000.0 * 0.0289644 / (StockAtmosphere.UniversalGasConstant * HomeSeaLevelTemperature);
        Assert.Equal(expected, atmosphere.SeaLevelDensity, 12);
        Assert.Equal(1.225, atmosphere.SeaLevelDensity, 3);
        Assert.Equal(101_325.0, atmosphere.SeaLevelPressure, 6);
        Assert.Equal(HomeSeaLevelTemperature, atmosphere.SeaLevelTemperature, 6);
    }

    /// <summary>
    /// docs/16 §4.1's other four bodies, so the conversion is checked against more than one composition.
    /// Expected densities are recomputed here from the published constants rather than copied from the
    /// implementation's own output.
    /// </summary>
    [Theory]
    [InlineData(506.625, 0.043, 420.0, 90_000.0)]  // Eve
    [InlineData(6.755, 0.043, 233.0, 50_000.0)]    // Duna
    [InlineData(1519.875, 0.0022, 200.0, 200_000.0)] // Jool
    [InlineData(60.795, 0.0289644, 277.0, 50_000.0)] // Laythe
    public void SeaLevelDensity_MatchesIdealGasLawForEveryBody(
        double pressureKPa, double molarMass, double seaLevelT, double depth)
    {
        var atmosphere = StockAtmosphere.Create(
            "body", pressureKPa, molarMass, 1.2,
            new[] { Keyframe.Explicit(0, seaLevelT, 0, 0), Keyframe.Explicit(depth, seaLevelT * 0.7, 0, 0) },
            depth, HomeBodyRadius);

        var expected = pressureKPa * 1000.0 * molarMass / (StockAtmosphere.UniversalGasConstant * seaLevelT);
        Assert.Equal(expected, atmosphere.SeaLevelDensity, 12);
        Assert.Equal(pressureKPa * 1000.0, atmosphere.SeaLevelPressure, 9);
    }

    /// <summary>
    /// The scale height follows this project's stated convention and nothing else: density at
    /// <c>atmosphereDepth</c> is <see cref="StockAtmosphere.TopDensityFraction"/> of sea level by
    /// construction, so <c>H = depth / ln(1/fraction)</c>.
    /// </summary>
    [Fact]
    public void ScaleHeight_FollowsTheDocumentedConvention()
    {
        var atmosphere = HomeAtmosphere();

        var expected = 70_000.0 / System.Math.Log(1.0 / StockAtmosphere.TopDensityFraction);
        Assert.Equal(expected, atmosphere.ScaleHeight, 9);

        // The convention restated as the property it is chosen to have: just below the top, density has
        // fallen to the stated fraction of sea level.
        var justBelowTop = atmosphere.SampleAltitude(70_000 - 1e-6).Density;
        Assert.Equal(
            atmosphere.SeaLevelDensity * StockAtmosphere.TopDensityFraction,
            justBelowTop,
            9);
    }

    [Fact]
    public void SampleAtSeaLevel_ReportsDecodedPressureAndTemperature()
    {
        var sample = HomeAtmosphere().SampleAltitude(0);

        Assert.Equal(1.225, sample.Density, 3);
        Assert.NotNull(sample.Pressure);
        Assert.Equal(101_325.0, sample.Pressure!.Value, 6);
        Assert.NotNull(sample.Temperature);
        Assert.Equal(HomeSeaLevelTemperature, sample.Temperature!.Value, 6);
    }

    [Fact]
    public void DensityAndPressure_AreZeroAtAndAboveAtmosphereDepth()
    {
        var atmosphere = HomeAtmosphere();

        foreach (var altitude in new[] { 70_000.0, 70_001.0, 250_000.0 })
        {
            var sample = atmosphere.SampleAltitude(altitude);
            Assert.Equal(0.0, sample.Density);
            Assert.Equal(0.0, sample.Pressure!.Value);
        }
    }

    [Fact]
    public void SampleRadialDistance_AgreesWithSampleAltitude()
    {
        var atmosphere = HomeAtmosphere();

        var byRadius = atmosphere.SampleRadialDistance(HomeBodyRadius + 12_345.0);
        var byAltitude = atmosphere.SampleAltitude(12_345.0);

        Assert.Equal(byAltitude.Density, byRadius.Density, 12);
        Assert.Equal(byAltitude.Pressure!.Value, byRadius.Pressure!.Value, 9);
    }

    /// <summary>docs/16 §3.2's table, reproduced exactly at every keyframe altitude.</summary>
    [Fact]
    public void Temperature_MatchesTheDecodedCurveAtEveryKeyframe()
    {
        var atmosphere = HomeAtmosphere();

        foreach (var keyframe in HomeTemperatureCurve())
            Assert.Equal(keyframe.Value, atmosphere.Temperature(keyframe.Time));

        // Outside the curve's range it clamps to the boundary keyframe, like the rest of the codebase.
        Assert.Equal(288.15f, atmosphere.Temperature(-1000));
        Assert.Equal(186.946f, atmosphere.Temperature(1_000_000));
    }

    /// <summary>
    /// The load-bearing negative result: the temperature curve's <b>shape</b> must not influence density
    /// or pressure. Two atmospheres agreeing only on T0 (and on pressure, molar mass and depth) must
    /// produce identical density and pressure at every altitude — if the shape ever leaked into the
    /// pressure path, this fails.
    /// </summary>
    [Fact]
    public void TemperatureCurveShape_DoesNotAffectDensityOrPressure()
    {
        var realistic = HomeAtmosphere();

        var absurd = StockAtmosphere.Create(
            "Kerbin",
            seaLevelPressureKPa: 101.325,
            meanMolarMass: 0.0289644,
            adiabaticIndex: 1.4,
            temperatureCurve: new[]
            {
                Keyframe.Explicit(0, 288.15f, 0, 0),
                Keyframe.Explicit(10_000, 4000, 0, 0),
                Keyframe.Explicit(40_000, 3, 0, 0),
                Keyframe.Explicit(70_000, 900, 0, 0),
            },
            atmosphereDepthMetres: 70_000,
            bodyRadius: HomeBodyRadius);

        Assert.Equal(realistic.SeaLevelDensity, absurd.SeaLevelDensity, 12);
        Assert.Equal(realistic.ScaleHeight, absurd.ScaleHeight, 12);

        for (var altitude = 0.0; altitude <= 80_000.0; altitude += 2_500.0)
        {
            var a = realistic.SampleAltitude(altitude);
            var b = absurd.SampleAltitude(altitude);
            Assert.Equal(a.Density, b.Density, 12);
            Assert.Equal(a.Pressure!.Value, b.Pressure!.Value, 9);

            // ...while the temperatures they report do of course differ, which is the point of keeping
            // the curve at all.
            Assert.NotNull(a.Temperature);
            Assert.NotNull(b.Temperature);
        }

        Assert.NotEqual(realistic.Temperature(10_000), absurd.Temperature(10_000));
    }

    [Fact]
    public void Create_RejectsAnEmptyTemperatureCurve()
    {
        Assert.Throws<ArgumentException>(() => StockAtmosphere.Create(
            "x", 101.325, 0.0289644, 1.4, Array.Empty<Keyframe>(), 70_000, HomeBodyRadius));
    }

    [Theory]
    [InlineData(0.0, 0.0289644, 1.4, 70_000.0, 600_000.0)]
    [InlineData(101.325, 0.0, 1.4, 70_000.0, 600_000.0)]
    [InlineData(101.325, 0.0289644, 0.0, 70_000.0, 600_000.0)]
    [InlineData(101.325, 0.0289644, 1.4, 0.0, 600_000.0)]
    [InlineData(101.325, 0.0289644, 1.4, 70_000.0, 0.0)]
    public void Create_RejectsNonPositiveConstants(
        double pressure, double molarMass, double gamma, double depth, double radius)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => StockAtmosphere.Create(
            "x", pressure, molarMass, gamma, HomeTemperatureCurve(), depth, radius));
    }

    // ---- AtmosphereSource ----

    [Fact]
    public void Source_WrappingStock_ReportsPressureAndTemperature()
    {
        var source = AtmosphereSource.FromStock(HomeAtmosphere());

        Assert.True(source.IsStock);
        Assert.False(source.IsEmpty);
        Assert.Equal(70_000.0, source.TopAltitude);
        Assert.Equal(HomeBodyRadius, source.BodyRadius);

        var sample = source.SampleAltitude(0);
        Assert.Equal(1.225, sample.Density, 3);
        Assert.Equal(101_325.0, sample.Pressure!.Value, 6);
        Assert.Equal(HomeSeaLevelTemperature, sample.Temperature!.Value, 6);

        var byRadius = source.SampleRadialDistance(HomeBodyRadius + 5_000);
        Assert.Equal(source.SampleAltitude(5_000).Density, byRadius.Density, 12);
    }

    /// <summary>
    /// The synthetic path is unchanged: same densities as the bare type, and pressure/temperature stay
    /// null because that model genuinely does not know them.
    /// </summary>
    [Fact]
    public void Source_WrappingSynthetic_BehavesExactlyLikeTheBareType()
    {
        var exponential = ExponentialAtmosphere.Create(1.2, 5_000, 70_000, HomeBodyRadius);
        var source = AtmosphereSource.FromExponential(exponential);

        Assert.False(source.IsStock);
        Assert.False(source.IsEmpty);
        Assert.Equal(1.2, source.SeaLevelDensity);
        Assert.Equal(5_000.0, source.ScaleHeight);

        foreach (var altitude in new[] { -100.0, 0.0, 1_000.0, 69_999.0, 70_000.0, 100_000.0 })
        {
            var expected = exponential.SampleAltitude(altitude);
            var actual = source.SampleAltitude(altitude);
            Assert.Equal(expected.Density, actual.Density);
            Assert.Null(actual.Pressure);
            Assert.Null(actual.Temperature);
        }
    }

    [Fact]
    public void Source_Default_SamplesAsVacuum()
    {
        var source = default(AtmosphereSource);

        Assert.True(source.IsEmpty);
        Assert.False(source.IsStock);
        Assert.Equal(0.0, source.SampleAltitude(0).Density);
        Assert.Equal(0.0, source.SampleRadialDistance(HomeBodyRadius).Density);
    }
}
