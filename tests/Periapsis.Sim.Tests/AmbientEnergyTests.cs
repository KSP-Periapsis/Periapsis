// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1491: the flight scene's flat ambient light follows the sun, so a pale part is dark at night.</summary>
public class AmbientEnergyTests
{
    [Fact]
    public void Full_in_daylight_and_the_night_share_with_no_sun()
    {
        Assert.True(System.Math.Abs(AtmosphereRules.AmbientEnergy(1.0) - 1.0) < 1e-9);
        Assert.True(System.Math.Abs(AtmosphereRules.AmbientEnergy(0.0) - AtmosphereRules.NightAmbientShare) < 1e-9);
    }

    [Fact]
    public void Rises_with_the_sun_and_is_clamped()
    {
        var low = AtmosphereRules.AmbientEnergy(0.25);
        var high = AtmosphereRules.AmbientEnergy(0.75);
        Assert.True(low > AtmosphereRules.NightAmbientShare && high > low && high < 1.0);
        Assert.True(System.Math.Abs(AtmosphereRules.AmbientEnergy(-3.0) - AtmosphereRules.AmbientEnergy(0.0)) < 1e-9);
        Assert.True(System.Math.Abs(AtmosphereRules.AmbientEnergy(7.0) - 1.0) < 1e-9);
    }
}
