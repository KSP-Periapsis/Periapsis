// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

public sealed class IvaGaugeRulesTests
{
    private static readonly (double, double)[] Table = { (0, 0), (35, 5), (70, 10), (115, 100), (167, 1000) };

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(5.0, 35.0)]
    [InlineData(7.5, 52.5)]
    [InlineData(55.0, 92.5)]
    [InlineData(1000.0, 167.0)]
    [InlineData(5000.0, 167.0)]
    [InlineData(-5.0, -35.0)]
    public void NeedleAngleFollowsTheTable(double value, double expected) =>
        Assert.InRange(IvaGaugeRules.NeedleAngle(Table, value), expected - 1e-9, expected + 1e-9);

    [Fact]
    public void AnEmptyTableReadsZero() => Assert.Equal(0.0, IvaGaugeRules.NeedleAngle(System.Array.Empty<(double, double)>(), 100.0));

    [Fact]
    public void AltimeterHandsTurnOncePerKilometreTenAndHundred()
    {
        var (l, m, s) = IvaGaugeRules.AltimeterHands(2500.0);
        Assert.InRange(l, 180.0 - 1e-9, 180.0 + 1e-9);
        Assert.InRange(m, 90.0 - 1e-9, 90.0 + 1e-9);
        Assert.InRange(s, 9.0 - 1e-9, 9.0 + 1e-9);
    }

    [Fact]
    public void FollowClosesTheGapWithoutPassingTheTarget()
    {
        var shown = 0.0;
        for (var i = 0; i < 30; i++)
        {
            shown = IvaGaugeRules.Follow(shown, 10.0, 1.0 / 60.0, IvaGaugeRules.NeedleRate);
            Assert.True(shown <= 10.0);
        }
        Assert.InRange(shown, 5.0, 10.0);
        // Frame-rate independent: one step of a second equals two of half a second.
        var one = IvaGaugeRules.Follow(0.0, 10.0, 1.0, 3.0);
        var two = IvaGaugeRules.Follow(IvaGaugeRules.Follow(0.0, 10.0, 0.5, 3.0), 10.0, 0.5, 3.0);
        Assert.InRange(one - two, -1e-9, 1e-9);
    }

    [Fact]
    public void ThereIsNoAirInSpace()
    {
        Assert.InRange(IvaGaugeRules.AtmosphereDepth(0.0), 1.0 - 1e-9, 1.0);
        Assert.True(IvaGaugeRules.AtmosphereDepth(100000.0) < 0.001);
    }

    [Fact]
    public void LampsForSystemsTheCraftLacksStayDark()
    {
        var hud = new FlightHudSnapshot { RcsEnabled = true, GearDown = true };
        Assert.True(IvaGaugeRules.IndicatorOn("RCS", hud));
        Assert.True(IvaGaugeRules.IndicatorOn("Gear", hud));
        Assert.False(IvaGaugeRules.IndicatorOn("Oxygen", hud));
        Assert.False(IvaGaugeRules.IndicatorOn("Airlock", hud));
        Assert.False(IvaGaugeRules.IndicatorOn("nonsense", hud));
    }
}
