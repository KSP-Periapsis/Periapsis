// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Settings;
using Xunit;

namespace Periapsis.Data.Tests;

/// <summary>The shared shadow-level, resolution-list and revert-countdown rules (plan 313).</summary>
public sealed class GraphicsRulesTests
{
    [Theory]
    [InlineData(GraphicsSettings.ShadowQualityOff, false, false, 0, 0)]
    [InlineData(GraphicsSettings.ShadowQualityLow, true, false, 2, 1024)]
    [InlineData(GraphicsSettings.ShadowQualityMedium, true, true, 2, 2048)]
    [InlineData(GraphicsSettings.ShadowQualityHigh, true, true, 4, 4096)]
    public void ShadowProfile_IsTheTable(int level, bool enabled, bool soft, int cascades, int texels)
    {
        var p = ShadowQualityRules.Profile(level);
        Assert.Equal(enabled, p.Enabled);
        Assert.Equal(soft, p.Soft);
        Assert.Equal(cascades, p.Cascades);
        Assert.Equal(texels, p.MapSizeTexels);
    }

    [Fact]
    public void ShadowProfile_ClampsOutOfRange()
    {
        Assert.Equal(GraphicsSettings.ShadowQualityHigh, ShadowQualityRules.Profile(99).Level);
        Assert.Equal(GraphicsSettings.ShadowQualityOff, ShadowQualityRules.Profile(-3).Level);
        Assert.Equal(4, ShadowQualityRules.Names.Count);
    }

    [Fact]
    public void Available_DedupesDropsBadSizesAndSortsLargestFirst()
    {
        var list = ResolutionRules.Available(new[] { (1280, 720), (1920, 1080), (1920, 1080), (0, 600), (1920, 1200), (1280, 1024), (-1, 5) });
        Assert.Equal(new[] { (1920, 1200), (1920, 1080), (1280, 1024), (1280, 720) }, list);
        Assert.Equal("1920x1080", ResolutionRules.Format(1920, 1080));
    }

    [Theory]
    [InlineData(5.0, 5)]
    [InlineData(4.01, 5)]
    [InlineData(0.2, 1)]
    [InlineData(0.0, 0)]
    [InlineData(-1.0, 0)]
    public void CountdownLabel_RoundsUp(double remaining, int label) => Assert.Equal(label, ResolutionRules.CountdownLabelSeconds(remaining));

    [Fact]
    public void Countdown_ExpiresOnceAndStopsAfterAnAnswer()
    {
        var c = new RevertCountdown();
        Assert.False(c.Tick(4.9));
        Assert.True(c.Running);
        Assert.True(c.Tick(0.2));
        Assert.Equal(RevertCountdown.State.Expired, c.Current);
        Assert.False(c.Tick(1.0));
        c.Confirm();
        Assert.Equal(RevertCountdown.State.Expired, c.Current);

        var kept = new RevertCountdown();
        kept.Confirm();
        Assert.False(kept.Tick(100.0));
        Assert.Equal(RevertCountdown.State.Confirmed, kept.Current);

        var reverted = new RevertCountdown(2.0);
        reverted.Revert();
        Assert.Equal(RevertCountdown.State.Reverted, reverted.Current);
    }

    [Fact]
    public void GodotSettings_ShadowLevelAndResolutionRoundTrip_AndLegacyShadowsKeyMeansLow()
    {
        var s = new GodotGraphicsSettings().WithShadowQuality(2).WithResolution(1600, 900);
        var back = GodotGraphicsSettings.FromHead(s.ToHead(null));
        Assert.Equal(2, back.ShadowQuality);
        Assert.Equal((1600, 900), (back.ResolutionWidth, back.ResolutionHeight));
        Assert.True(back.Shadows);

        var legacy = GodotGraphicsSettings.FromHead(HeadSettings.Empty.With("shadows", "true"));
        Assert.Equal(GraphicsSettings.ShadowQualityLow, legacy.ShadowQuality);
        Assert.False(legacy.HasResolution);
    }

    [Fact]
    public void GodotSettings_FpsCounter_IsOffByDefault_RoundTrips_AndKeepsTheOtherOptions()
    {
        var fresh = new GodotGraphicsSettings();
        Assert.False(fresh.ShowFps);
        Assert.Equal(GodotGraphicsSettings.FpsCornerTopLeft, fresh.FpsCorner);
        Assert.False(GodotGraphicsSettings.FromHead(null).ShowFps);

        var s = new GodotGraphicsSettings().WithShadowQuality(2).WithShowFps(true).WithFpsCorner(GodotGraphicsSettings.FpsCornerBottomRight).WithVSync(false);
        var back = GodotGraphicsSettings.FromHead(s.ToHead(null));
        Assert.True(back.ShowFps);
        Assert.Equal(GodotGraphicsSettings.FpsCornerBottomRight, back.FpsCorner);
        Assert.Equal(2, back.ShadowQuality);
        Assert.False(back.VSync);
        // Changing another option keeps the counter's.
        Assert.True(back.WithMsaa(4).ShowFps);
        // A hand-edited corner outside the four is the default.
        Assert.Equal(GodotGraphicsSettings.FpsCornerTopLeft, GodotGraphicsSettings.FromHead(HeadSettings.Empty.With("fpsCorner", "9")).FpsCorner);
    }

    [Theory]
    [InlineData(true, 60, true, 0)]
    [InlineData(true, 60, false, 0)]
    [InlineData(false, 60, true, FrameCapRules.StaticScreenFps)]
    [InlineData(false, 0, true, FrameCapRules.StaticScreenFps)]
    [InlineData(false, 0, false, 0)]
    [InlineData(false, 144, false, 144)]
    [InlineData(false, 100, false, 60)]
    [InlineData(false, -5, false, 0)]
    public void FrameCap_Effective(bool vsync, int maxFps, bool staticScreen, int expected) =>
        Assert.Equal(expected, FrameCapRules.Effective(vsync, maxFps, staticScreen));

    [Fact]
    public void MaxFps_DefaultsOff_RoundTripsAndClamps()
    {
        Assert.Equal(0, GodotGraphicsSettings.CreateDefault().MaxFps);
        var set = GodotGraphicsSettings.CreateDefault().WithMaxFps(144);
        Assert.Equal(144, GodotGraphicsSettings.FromHead(set.ToHead(null)).MaxFps);
        Assert.Equal(240, GodotGraphicsSettings.CreateDefault().WithMaxFps(1000).MaxFps);
        Assert.Equal(FrameCapRules.MaxFpsOptions.Count, FrameCapRules.Names.Count);
    }

    [Theory]
    [InlineData(PlaneControlLayoutRules.Never, true, false)]
    [InlineData(PlaneControlLayoutRules.PlanesOnly, true, true)]
    [InlineData(PlaneControlLayoutRules.PlanesOnly, false, false)]
    [InlineData(PlaneControlLayoutRules.Always, false, true)]
    [InlineData(99, false, false)] // out of range is the default, planes only
    public void PlaneLayout_ShouldSwap(int mode, bool isPlane, bool expected) =>
        Assert.Equal(expected, PlaneControlLayoutRules.ShouldSwap(mode, isPlane));

    [Theory]
    [InlineData("Plane", false, false, true)]
    [InlineData("Plane", false, true, true)]
    [InlineData(null, true, false, true)]
    [InlineData("Ship", true, false, true)]
    [InlineData(null, true, true, false)] // a rover with a jet keeps the normal layout
    [InlineData("Rover", true, true, false)]
    [InlineData(null, false, false, false)] // a rocket
    [InlineData(null, false, true, false)]
    public void PlaneLayout_IsPlane(string? given, bool jet, bool wheels, bool expected) =>
        Assert.Equal(expected, PlaneControlLayoutRules.IsPlane(given, jet, wheels));

    [Fact]
    public void PlaneLayout_DefaultsToPlanesOnly_AndRoundTrips()
    {
        Assert.Equal(PlaneControlLayoutRules.PlanesOnly, GodotGraphicsSettings.CreateDefault().PlaneControlLayout);
        var always = GodotGraphicsSettings.CreateDefault().WithPlaneControlLayout(PlaneControlLayoutRules.Always);
        Assert.Equal(PlaneControlLayoutRules.Always, GodotGraphicsSettings.FromHead(always.ToHead(null)).PlaneControlLayout);
    }
}
