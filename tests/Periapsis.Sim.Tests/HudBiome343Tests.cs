// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 343: the biome row of the flight readouts.</summary>
public class HudBiome343Tests
{
    [Fact]
    public void Biome_text_is_the_display_name_or_a_dash()
    {
        Assert.Equal("Grasslands", HudText.BiomeValue(new FlightHudSnapshot { BiomeDisplayName = "Grasslands" }));
        Assert.Equal("Launch Pad", HudText.BiomeValue(new FlightHudSnapshot { BiomeDisplayName = "Launch Pad" }));
        Assert.Equal("\u2014", HudText.BiomeValue(new FlightHudSnapshot { BiomeDisplayName = null }));
        Assert.Equal("\u2014", HudText.BiomeValue(new FlightHudSnapshot { BiomeDisplayName = "" }));
    }
}
