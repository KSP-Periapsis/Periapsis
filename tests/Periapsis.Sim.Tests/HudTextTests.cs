// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>Hand-value cases for the shared HUD text rules (plan 266).</summary>
public class HudTextTests
{
    [Theory]
    [InlineData(99_999.6, "100.0 km")]
    [InlineData(99_999.4, "99,999 m")]
    [InlineData(100_000.0, "100.0 km")]
    [InlineData(1_400_000.0, "1,400.0 km")]
    [InlineData(250.0, "250 m")]
    public void ApsisMarkers_UseOneUnitRule_ForBothApoapsisAndPeriapsis(double altitude, string expected)
    {
        Assert.Equal("Pe " + expected, OrbitLines.MarkerLabel(OrbitMarkerKind.Periapsis, altitude));
        Assert.Equal("Ap " + expected, OrbitLines.MarkerLabel(OrbitMarkerKind.Apoapsis, altitude));
    }

    [Fact]
    public void Speed_formatting()
    {
        Assert.Equal("1,850 m/s", HudText.FormatSpeed(1850));
        Assert.Equal("264 m/s", HudText.FormatSpeed(264.4));
        Assert.Equal("12.3 m/s", HudText.FormatSpeed(12.34));
        Assert.Equal("-5.0 m/s", HudText.FormatSpeed(-5.0));
        Assert.Equal("1,234,568 m/s", HudText.FormatSpeed(1234567.8));
    }

    [Fact]
    public void Distance_formatting()
    {
        Assert.Equal("12,345 m", HudText.FormatDistance(12345.4));
        Assert.Equal("100.0 km", HudText.FormatDistance(100000));
        Assert.Equal("100.0 km", HudText.FormatDistance(99999.6));
        Assert.Equal("99,999 m", HudText.FormatDistance(99999.4));
        Assert.Equal("-100.0 km", HudText.FormatDistance(-99999.9));
        Assert.Equal("1,234.6 km", HudText.FormatDistance(1234567));
    }

    [Fact]
    public void Duration_by_hand()
    {
        Assert.Equal("0.0s", HudText.FormatDuration(-3));
        Assert.Equal("12.3s", HudText.FormatDuration(12.34));
        Assert.Equal("59.9s", HudText.FormatDuration(59.9));
        Assert.Equal("1:00.0", HudText.FormatDuration(60));
        Assert.Equal("2:05.5", HudText.FormatDuration(125.5));
        Assert.Equal("10:03.0", HudText.FormatDuration(603));
    }

    [Fact]
    public void Situation_line()
    {
        Assert.Equal("Landed", HudText.SituationLine(VesselSituation.Landed, null));
        Assert.Equal("Landed, Grasslands", HudText.SituationLine(VesselSituation.Landed, "Grasslands"));
        Assert.Equal("Flying over Shores", HudText.SituationLine(VesselSituation.Flying, "Shores"));
        Assert.Equal("Sub-orbital", HudText.SituationLine(VesselSituation.SubOrbital, ""));
        Assert.Equal("Orbiting over Ocean", HudText.SituationLine(VesselSituation.Orbiting, "Ocean"));
        Assert.Equal("Escaping", HudText.SituationLine(VesselSituation.Escaping, null));
    }

    [Fact]
    public void Mode_names_tags_and_captions()
    {
        Assert.Equal("surface", HudText.ModeNameForDisplay(FlightViewMode.Surface));
        Assert.Equal("rover", HudText.ModeNameForDisplay(FlightViewMode.Rover));
        Assert.Equal("docking", HudText.ModeNameForDisplay(FlightViewMode.Docking));
        Assert.Equal("orbit", HudText.ModeNameForDisplay(FlightViewMode.Orbit));
        Assert.Equal("srf", HudText.SpeedTag(FlightViewMode.Rover));
        Assert.Equal("tgt", HudText.SpeedTag(FlightViewMode.Docking));
        Assert.Equal("obt", HudText.SpeedTag(FlightViewMode.Orbit));
        Assert.Equal("SURFACE VELOCITY", HudText.SpeedCaption(FlightViewMode.Surface));
        Assert.Equal("ORBITAL VELOCITY", HudText.SpeedCaption(FlightViewMode.Orbit));
    }

    [Fact]
    public void Speed_for_mode_picks_the_frame_and_the_line_reads_it()
    {
        var s = new FlightHudSnapshot
        {
            SurfaceSpeedMetresPerSecond = 100, OrbitalSpeedMetresPerSecond = 2200, TargetRelativeSpeedMetresPerSecond = 3.5,
            EffectiveViewMode = FlightViewMode.Surface,
        };
        Assert.Equal(100, HudText.SpeedForMode(s));
        Assert.Equal("v 100.0 srf", HudText.SpeedLine(s));
        Assert.Equal(2200, HudText.SpeedForMode(s with { EffectiveViewMode = FlightViewMode.Orbit }));
        Assert.Equal(3.5, HudText.SpeedForMode(s with { EffectiveViewMode = FlightViewMode.Docking }));
        Assert.Equal(2200, HudText.SpeedForMode(s with { EffectiveViewMode = FlightViewMode.Docking, TargetRelativeSpeedMetresPerSecond = null }));
    }

    [Fact]
    public void Altitude_line_shows_both_only_when_they_differ()
    {
        var s = new FlightHudSnapshot { RadarAltitudeMetres = 120.4, SeaLevelAltitudeMetres = 133.2 };
        Assert.Equal("alt 120 m  asl 133 m", HudText.AltitudeLine(s));
        Assert.Equal("alt 13.71 m", HudText.AltitudeLine(new FlightHudSnapshot { RadarAltitudeMetres = 13.5, SeaLevelAltitudeMetres = 13.71 }));
    }

    [Fact]
    public void Hold_button_states()
    {
        var s = new FlightHudSnapshot { StabilityAssistEnabled = true, DirectionalHoldAvailable = true, ActiveHoldMode = StabilityHoldMode.Prograde };
        Assert.Equal(HudText.HoldButtonState.Active, HudText.HoldButton(StabilityHoldMode.Prograde, s));
        Assert.Equal(HudText.HoldButtonState.Idle, HudText.HoldButton(StabilityHoldMode.Normal, s));
        Assert.Equal(HudText.HoldButtonState.Idle, HudText.HoldButton(StabilityHoldMode.Current, s));
        Assert.Equal(HudText.HoldButtonState.Unavailable, HudText.HoldButton(StabilityHoldMode.Target, s));
        Assert.Equal(HudText.HoldButtonState.Unavailable, HudText.HoldButton(StabilityHoldMode.Manoeuvre, s));
        Assert.Equal(HudText.HoldButtonState.Idle, HudText.HoldButton(StabilityHoldMode.Target, s with { TargetDistanceMetres = 50 }));
        Assert.Equal(HudText.HoldButtonState.Idle, HudText.HoldButton(StabilityHoldMode.Manoeuvre, s with { ManoeuvreNodeCount = 1 }));
        Assert.Equal(HudText.HoldButtonState.Greyed, HudText.HoldButton(StabilityHoldMode.Normal, s with { DirectionalHoldAvailable = false }));
        Assert.Equal(HudText.HoldButtonState.Greyed, HudText.HoldButton(StabilityHoldMode.Normal, s with { StabilityAssistEnabled = false }));
        Assert.Equal(HudText.HoldButtonState.Active, HudText.HoldButton(StabilityHoldMode.Prograde, s with { StabilityAssistEnabled = false }));
    }
}
