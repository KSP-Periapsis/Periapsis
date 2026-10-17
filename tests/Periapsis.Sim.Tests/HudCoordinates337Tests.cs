// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Settings;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 337: the flight readouts' latitude, longitude and height over terrain, and the setting that hides them.</summary>
public class HudCoordinates337Tests
{
    [Fact]
    public void Texts()
    {
        var s = new FlightHudSnapshot { LatitudeDegrees = -0.0969, LongitudeDegrees = -74.5576, AboveTerrainMetres = 12.34 };
        Assert.Equal("-0.097  -74.558", HudText.CoordinatesValue(s));
        Assert.Equal("12.3 m", HudText.AboveTerrainValue(s));
        Assert.Equal(HudText.FormatDistance(1500), HudText.AboveTerrainValue(s with { AboveTerrainMetres = 1500 }));
    }

    [Fact]
    public void Setting_defaults_on_and_round_trips()
    {
        Assert.True(GodotGraphicsSettings.CreateDefault().ShowCoordinates);
        Assert.True(GodotGraphicsSettings.FromHead(null).ShowCoordinates);
        var off = GodotGraphicsSettings.CreateDefault().WithShowCoordinates(false).WithShowFps(true);
        var back = GodotGraphicsSettings.FromHead(off.ToHead(null));
        Assert.False(back.ShowCoordinates);
        Assert.True(back.ShowFps);
        Assert.True(back.WithShowCoordinates(true).ShowCoordinates);
    }
}
