// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Aero;
using Periapsis.Sim.Curves;

namespace Periapsis.Sim.Tests;

/// <summary>
/// <see cref="StockAtmosphere"/> with a stored pressure curve (docs/16 §5.5, plan 146). The fixture is the home
/// body's eighth curve exactly as <c>assetprobe curvescan</c> prints it (kilopascals against metres); the
/// corpus-backed read of the same curve is covered by <c>Periapsis.Data.Tests.AtmosphereReaderTests</c>.
/// </summary>
public class StockPressureCurveTests
{
    private const double HomeBodyRadius = 600_000.0;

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

    /// <summary>docs/16 §5.5's home-body curve 8: altitude (m) → pressure (kPa), 21 keyframes.</summary>
    private static IReadOnlyList<Keyframe> HomePressureCurve() => new[]
    {
        Keyframe.Explicit(0f, 101.324997f, 0f, -0.0150163f),
        Keyframe.Explicit(1241.02502f, 84.0291595f, -0.0128985f, -0.0128983f),
        Keyframe.Explicit(2439.59302f, 69.6813812f, -0.0110788f, -0.0110786f),
        Keyframe.Explicit(3597.11011f, 57.7800102f, -0.00951548f, -0.00951534f),
        Keyframe.Explicit(4714.94189f, 47.9086189f, -0.00817254f, -0.00817242f),
        Keyframe.Explicit(5794.40918f, 39.7214813f, -0.00701892f, -0.00701881f),
        Keyframe.Explicit(6836.79102f, 32.9316902f, -0.00602797f, -0.00602788f),
        Keyframe.Explicit(7843.32812f, 27.3010902f, -0.00517678f, -0.0051767f),
        Keyframe.Explicit(8815.21973f, 22.6320591f, -0.00444566f, -0.00444558f),
        Keyframe.Explicit(10786.4199f, 15.3683996f, -0.00301653f, -0.00301646f),
        Keyframe.Explicit(12101.4004f, 11.8731298f, -0.00232927f, -0.00232922f),
        Keyframe.Explicit(13417.0498f, 9.17279816f, -0.00179859f, -0.00179855f),
        Keyframe.Explicit(16678.4707f, 4.84226084f, -0.000944854f, -0.000944832f),
        Keyframe.Explicit(21143.0996f, 2.05009699f, -0.00038941f, -0.0003894f),
        Keyframe.Explicit(26977.9199f, 0.690592885f, -0.000125256f, -0.000125253f),
        Keyframe.Explicit(33593.8203f, 0.220173404f, -3.62688E-05f, -3.62679E-05f),
        Keyframe.Explicit(42081.8711f, 0.0576846898f, -9.06316E-06f, -9.06297E-06f),
        Keyframe.Explicit(49312.1289f, 0.0175379403f, -3.0294E-06f, -3.02933E-06f),
        Keyframe.Explicit(56669.9492f, 0.00459182402f, -8.82717E-07f, -8.827E-07f),
        Keyframe.Explicit(62300.8398f, 0.00149707205f, -3.07709E-07f, -3.07703E-07f),
        Keyframe.Explicit(70000f, 0f, 0f, 0f),
    };

    private static StockAtmosphere Home(IReadOnlyList<Keyframe>? pressure = null) => StockAtmosphere.Create(
        "Kerbin", 101.325, 0.0289644, 1.4, HomeTemperatureCurve(), 70_000, HomeBodyRadius, pressure);

    [Fact]
    public void WithoutCurve_ModeIsFallbackAndUnchanged()
    {
        var atmosphere = Home();

        Assert.False(atmosphere.HasStoredPressureCurve);
        Assert.Null(atmosphere.PressureKeyframes);
        Assert.Equal(101_325.0, atmosphere.SeaLevelPressure, 6);
    }

    /// <summary>At every stored keyframe the sampled pressure is the stored value, in pascals.</summary>
    [Fact]
    public void Pressure_EqualsStoredValueAtEveryKeyframe()
    {
        var atmosphere = Home(HomePressureCurve());

        Assert.True(atmosphere.HasStoredPressureCurve);
        foreach (var k in HomePressureCurve().Take(20)) // the last key is the top, tested separately
        {
            var sample = atmosphere.SampleAltitude(k.Time);
            Assert.Equal(k.Value * 1000.0, sample.Pressure!.Value, tolerance: k.Value * 1000.0 * 1e-9);
        }
    }

    /// <summary>Density is the ideal gas law on the sampled pressure and the stored temperature.</summary>
    [Theory]
    [InlineData(0.0)]
    [InlineData(2_439.59302)]
    [InlineData(8_815.21973)]
    [InlineData(21_143.0996)]
    [InlineData(33_593.8203)]
    [InlineData(5_000.0)]  // between keyframes
    [InlineData(45_000.0)]
    public void Density_IsPressureOverGasConstantTimesTemperature(double altitude)
    {
        var atmosphere = Home(HomePressureCurve());

        var sample = atmosphere.SampleAltitude(altitude);
        var expected = sample.Pressure!.Value * 0.0289644 /
                       (StockAtmosphere.UniversalGasConstant * atmosphere.Temperature(altitude));
        Assert.Equal(expected, sample.Density, tolerance: expected * 1e-12);
        Assert.True(sample.Density > 0);
    }

    [Fact]
    public void SeaLevel_FollowsTheCurveAndMatchesPublishedDensity()
    {
        var atmosphere = Home(HomePressureCurve());

        Assert.Equal(101_325.0, atmosphere.SeaLevelPressure, 2);
        Assert.Equal(1.225, atmosphere.SeaLevelDensity, 3);
        Assert.Equal(atmosphere.SeaLevelDensity, atmosphere.SampleAltitude(0).Density, 12);
    }

    /// <summary>
    /// The stored profile is not the fallback's: at 33.6 km the stored pressure is 220 Pa where the
    /// isothermal convention (H = depth / ln 1000 ≈ 10.1 km) gives ≈ 3.6 kPa.
    /// </summary>
    [Fact]
    public void StoredCurve_ReplacesTheScaleHeightConvention()
    {
        var stored = Home(HomePressureCurve()).SampleAltitude(33_593.8203);
        var fallback = Home().SampleAltitude(33_593.8203);

        Assert.Equal(220.173404, stored.Pressure!.Value, 3);
        Assert.True(fallback.Pressure!.Value > 10 * stored.Pressure.Value);
    }

    /// <summary>Pressure never rises with altitude, never goes negative, across the whole range.</summary>
    [Fact]
    public void Pressure_IsMonotoneNonIncreasingAndNonNegative()
    {
        var atmosphere = Home(HomePressureCurve());

        var previous = double.MaxValue;
        for (var h = 0.0; h <= 70_000.0; h += 25.0)
        {
            var p = atmosphere.SampleAltitude(h).Pressure!.Value;
            Assert.True(p >= 0, $"negative pressure at {h} m");
            Assert.True(p <= previous * (1 + 1e-12), $"pressure rose at {h} m: {p} > {previous}");
            previous = p;
        }
    }

    [Fact]
    public void AtAndAboveTop_PressureAndDensityAreZeroButTemperatureReports()
    {
        var atmosphere = Home(HomePressureCurve());

        foreach (var h in new[] { 70_000.0, 70_001.0, 500_000.0 })
        {
            var sample = atmosphere.SampleAltitude(h);
            Assert.Equal(0.0, sample.Density);
            Assert.Equal(0.0, sample.Pressure);
            Assert.True(sample.Temperature > 0);
        }
    }

    [Fact]
    public void BelowDatum_IsClampedToSeaLevel()
    {
        var atmosphere = Home(HomePressureCurve());

        var below = atmosphere.SampleAltitude(-250.0);
        var surface = atmosphere.SampleAltitude(0.0);
        Assert.Equal(surface.Pressure, below.Pressure);
        Assert.Equal(surface.Density, below.Density);
    }

    [Fact]
    public void RadialDistance_MatchesAltitudeSampling()
    {
        var atmosphere = Home(HomePressureCurve());

        var viaRadius = atmosphere.SampleRadialDistance(HomeBodyRadius + 12_101.4004);
        var viaAltitude = atmosphere.SampleAltitude(12_101.4004);
        Assert.Equal(viaAltitude.Pressure!.Value, viaRadius.Pressure!.Value, tolerance: 1e-6);
        Assert.Equal(viaAltitude.Density, viaRadius.Density, tolerance: 1e-12);
    }

    [Fact]
    public void AtmosphereSource_ExposesStoredPressure()
    {
        var source = AtmosphereSource.FromStock(Home(HomePressureCurve()));

        var sample = source.SampleAltitude(8_815.21973);
        Assert.Equal(22_632.0591, sample.Pressure!.Value, 3);
    }

    [Fact]
    public void Create_RejectsMalformedCurves()
    {
        Assert.Throws<ArgumentException>(() => Home(new[] { Keyframe.Explicit(0, 101, 0, 0) }));
        Assert.Throws<ArgumentException>(() => Home(new[]
        {
            Keyframe.Explicit(0, 101, 0, 0), Keyframe.Explicit(70_000, 0, 0, 0), Keyframe.Explicit(50_000, 1, 0, 0),
        }));
        Assert.Throws<ArgumentException>(() => Home(new[]
        {
            Keyframe.Explicit(0, 101, 0, 0), Keyframe.Explicit(70_000, -1, 0, 0),
        }));
        Assert.Throws<ArgumentException>(() => Home(new[]
        {
            Keyframe.Explicit(0, 0, 0, 0), Keyframe.Explicit(70_000, 0, 0, 0),
        }));
    }
}
