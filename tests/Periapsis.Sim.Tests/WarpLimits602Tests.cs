// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Linq;
using Periapsis.Data.Scene;
using Periapsis.Data.Tests;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 602: a body's own time-warp altitude limits decide the rails rate. Owner report: in a 13 km by 24 km orbit of the
/// airless moon, 10x was refused because the flat 20 km space line applied; the install's limits for that body say 5,000 m.
/// </summary>
public sealed class WarpLimits602Tests
{
    private const string MoonText = """
        BODY
        {
            id = 2
            name = Moonlike
            mu = 6.5138398e10
            radius = 200000
            soi = 2429559
            parent = 0
            rotPeriod = 138984
            warpAltitudeLimits = 0 5000 5000 10000 25000 50000 100000 200000
        }
        """;

    private static Periapsis.Sim.Presentation.DemoFreePlaySession At(double altitudeMetres) =>
        TestCraftHelper.CreateSession(spawnOnPad: false, bodyId: 2, altitudeAboveSurface: altitudeMetres, bodiesConfigText: MoonText);

    [Theory]
    [InlineData(3_000, 10.0, 5.0)]    // below 5 km: only the physics rates
    [InlineData(13_000, 10.0, 10.0)]  // the owner's orbit: 10x is allowed from 5 km
    [InlineData(13_000, 50.0, 50.0)]  // 50x from 10 km
    [InlineData(13_000, 100.0, 50.0)] // 100x needs 25 km: falls to the highest allowed
    [InlineData(24_000, 100.0, 50.0)]
    [InlineData(30_000, 100.0, 100.0)]
    [InlineData(30_000, 1000.0, 100.0)]
    public void The_moon_uses_its_own_limits(double altitude, double requested, double expected)
    {
        var session = At(altitude);
        Assert.Equal(expected, session.ClampWarpRate(requested));
    }

    // Plan 786: the hub's sun button refused a craft at 73 km because the top step was not granted there.
    [Theory]
    [InlineData(3_000, false)]
    [InlineData(13_000, true)]
    [InlineData(73_000, true)]
    public void Hub_can_warp_on_rails_when_any_rails_rate_is_granted(double altitude, bool expected)
    {
        var session = At(altitude);
        Assert.Equal(expected, session.CanWarpOnRails());
    }

    [Fact]
    public void Hub_morning_skip_steps_a_low_orbit_on_rails()
    {
        var session = At(73_000);
        var top = Periapsis.Sim.Time.TimeWarp.Steps[^1];
        Assert.True(session.ClampWarpRate(top) < top); // flown: the altitude limit caps it
        session.Frozen = true; // the hub: nobody flies the craft
        Assert.Equal(top, session.ClampWarpRate(top), 6);
        Assert.True(session.CanWarpOnRails());
        var ut = session.UniversalTime;
        session.Frozen = false;
        session.Step(600.0, Periapsis.Sim.Time.TimeWarp.PhysicsMaxRate + 1.0);
        Assert.True(System.Math.Abs(session.UniversalTime - (ut + 600.0)) < 1e-3);
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Stock_limits_come_from_the_install_per_body()
    {
        var data = KspCorpus.KspDataDirectoryRequired;
        var text = InstallCache.StockBodiesText(data);
        var bodies = BodyCatalogueConfig.Parse(text).ToList();
        var mun = bodies.Single(b => b.Name == "Mun");
        var home = bodies.Single(b => b.Name == "Kerbin");

        Assert.Equal(new double[] { 0, 5000, 5000, 10000, 25000, 50000, 100000, 200000 }, mun.WarpAltitudeLimits);
        Assert.Equal(new double[] { 0, 30000, 30000, 60000, 120000, 240000, 480000, 600000 }, home.WarpAltitudeLimits);

        // Before: the 20 km (moon) and 70 km (home) space lines refused every rails rate below them.
        Assert.True(SpaceBoundary.WarpAllowedAt(mun, 10.0, 13_000));
        Assert.False(SpaceBoundary.WarpAllowedAt(mun, 10.0, 4_000));
        // Plan 631: the home planet's list says 10x from 30 km, but on-rails warp is never allowed inside the atmosphere (to 70 km).
        Assert.False(SpaceBoundary.WarpAllowedAt(home, 10.0, 35_000));
        Assert.True(SpaceBoundary.WarpAllowedAt(home, 10.0, 75_000));
        Assert.False(SpaceBoundary.WarpAllowedAt(home, 10.0, 25_000));
        Assert.False(SpaceBoundary.WarpAllowedAt(home, 100.0, 100_000));
        Assert.True(SpaceBoundary.WarpAllowedAt(home, 100.0, 130_000));
    }
}
