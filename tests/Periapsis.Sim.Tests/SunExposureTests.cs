// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Periapsis.Sim.Math;
using Periapsis.Sim.Resources;
using Xunit;

namespace Periapsis.Sim.Tests;

public sealed class SunExposureTests
{
    private const double PlanetRadius = 6.0e5;
    private const double SunRadius = 2.6e8;
    private static readonly Vec3 SunPos = new(1.35e10, 0, 0);

    private static readonly List<SunExposure.Occluder> Planet = new() { new SunExposure.Occluder(5, Vec3.Zero, PlanetRadius) };

    [Fact]
    public void FullSun_OnTheDaySide_IsOne()
    {
        Assert.Equal(1.0, SunExposure.Fraction(new Vec3(7e5, 0, 0), SunPos, SunRadius, Planet), 12);
    }

    [Fact]
    public void Umbra_OnTheNightSide_IsZero()
    {
        Assert.Equal(0.0, SunExposure.Fraction(new Vec3(-7e5, 0, 0), SunPos, SunRadius, Planet), 12);
        Assert.Equal(0.0, SunExposure.Fraction(new Vec3(-3e6, 1e5, 0), SunPos, SunRadius, Planet), 12);
    }

    [Fact]
    public void Penumbra_AtTheShadowEdge_IsBetweenZeroAndOne()
    {
        // 3,000 km behind the planet the umbra is about 480 km wide of the axis; the sun's disc is about 0.15 degrees... step across the edge.
        var behind = -3.0e6;
        var previous = 0.0;
        var sawBetween = false;
        for (var y = 4.5e5; y < 8.0e5; y += 1e4)
        {
            var share = SunExposure.Fraction(new Vec3(behind, y, 0), SunPos, SunRadius, Planet);
            Assert.InRange(share, previous - 1e-9, 1.0);
            if (share > 0.01 && share < 0.99)
                sawBetween = true;
            previous = share;
        }
        Assert.True(sawBetween);
        Assert.Equal(1.0, previous, 6);
    }

    [Fact]
    public void BeyondTheUmbraTip_TheSunIsAnAnnulus()
    {
        // The umbra ends at about 3.1e7 m; 6e7 m behind, the planet's disc is smaller than the sun's, so 1 - (rb/rs)^2 of the sun shows on the axis (about 0.73).
        var share = SunExposure.Fraction(new Vec3(-6e7, 0, 0), SunPos, SunRadius, Planet);
        Assert.InRange(share, 0.6, 0.85);
    }

    [Fact]
    public void ABodyBeyondTheStar_OrBehindThePoint_DoesNotShade()
    {
        var behind = new List<SunExposure.Occluder> { new(9, new Vec3(-1e7, 0, 0), 5e6) };
        Assert.Equal(1.0, SunExposure.Fraction(Vec3.Zero, SunPos, SunRadius, behind), 12);
    }

    [Fact]
    public void VisibleShare_Limits()
    {
        Assert.Equal(1.0, SunExposure.VisibleShare(0.1, 0.3, 0.5), 12);
        Assert.Equal(0.0, SunExposure.VisibleShare(0.1, 0.3, 0.1), 12);
        Assert.Equal(0.75, SunExposure.VisibleShare(0.2, 0.1, 0.0), 12);
    }
}
