// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Thermal;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 130: the recovery temperature's blend with the shipped band and exponent.</summary>
public class HeatingLerp130Tests
{
    private const double Scalar = 21.0;
    private const double Exponent = 0.75;

    [Fact]
    public void Defaults_are_plan_070s_linear_blend()
    {
        var linear = PartThermalModel.RecoveryTemperature(270.6, 1093, 3.31, Scalar, Exponent);
        var explicitLinear = PartThermalModel.RecoveryTemperature(270.6, 1093, 3.31, Scalar, Exponent, 2, 5, 1);
        Assert.Equal(linear, explicitLinear, 9);
    }

    [Fact]
    public void Cubic_blend_at_mach_3_3_is_far_below_the_linear_one()
    {
        // The plan 129 condition: 38.4 km, 1,093 m/s, Mach 3.31.
        var linear = PartThermalModel.RecoveryTemperature(270.6, 1093, 3.31, Scalar, Exponent, 2, 5, 1);
        var cubic = PartThermalModel.RecoveryTemperature(270.6, 1093, 3.31, Scalar, Exponent, 2, 5, 3);

        var stagnation = 270.6 * (1 + 0.2 * 3.31 * 3.31);
        var shock = Scalar * System.Math.Pow(1093, Exponent);
        var w = System.Math.Pow((3.31 - 2) / 3.0, 3);
        Assert.Equal((1 - w) * stagnation + w * shock, cubic, 6);
        Assert.True(cubic < 1200, $"cubic blend {cubic:F0} K should sit under a 1200 K part limit");
        Assert.True(linear > 2000, $"linear blend {linear:F0} K");
    }

    [Fact]
    public void Outside_the_band_the_exponent_changes_nothing()
    {
        foreach (var (speed, mach) in new[] { (300.0, 1.0), (2300.0, 7.0), (4000.0, 12.0) })
        {
            var linear = PartThermalModel.RecoveryTemperature(250, speed, mach, Scalar, Exponent, 2, 5, 1);
            var cubic = PartThermalModel.RecoveryTemperature(250, speed, mach, Scalar, Exponent, 2, 5, 3);
            Assert.Equal(linear, cubic, 9);
        }
    }
}
