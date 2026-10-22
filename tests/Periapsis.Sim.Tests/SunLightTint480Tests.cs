// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 480: the colour of the sun's light (the sea's glint, the ground): white by day, the disc's colour as the sun sinks.</summary>
public class SunLightTint480Tests
{
    [Fact]
    public void HighSun_LeavesTheLightWhite()
    {
        var t = AtmosphereRules.LightTint(new Vec3(1.0, 0.9, 0.75));
        Assert.Equal(1.0, t.X, 9);
        Assert.Equal(1.0, t.Y, 9);
        Assert.Equal(1.0, t.Z, 9);
        Assert.Equal(1.0, AtmosphereRules.LightTint(new Vec3(1, 1, 1)).Z, 9);
    }

    [Fact]
    public void LowSun_TakesTheSunlightColourWhole()
    {
        var sunset = new Vec3(1.0, 0.2176, 0.007);
        var t = AtmosphereRules.LightTint(sunset);
        Assert.Equal(sunset.X, t.X, 9);
        Assert.Equal(sunset.Y, t.Y, 9);
        Assert.Equal(sunset.Z, t.Z, 9);
    }

    [Fact]
    public void BetweenTheTwo_FadesInSteadily()
    {
        var a = AtmosphereRules.LightTint(new Vec3(1.0, 0.75, 0.4));
        var b = AtmosphereRules.LightTint(new Vec3(1.0, 0.55, 0.2));
        Assert.InRange(a.Y, 0.75, 1.0);
        Assert.True(b.Y < a.Y, "a lower sun reddens the light more");
        Assert.True(b.Z < a.Z);
    }

    [Fact]
    public void ASunFullyExtinguished_GivesNoLight()
    {
        var t = AtmosphereRules.LightTint(Vec3.Zero);
        Assert.Equal(0.0, t.X, 9);
        Assert.Equal(0.0, t.Y, 9);
        Assert.Equal(0.0, t.Z, 9);
    }
}
