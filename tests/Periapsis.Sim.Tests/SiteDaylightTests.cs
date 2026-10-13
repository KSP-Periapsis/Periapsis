// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

public class SiteDaylightTests
{
    // Star at the origin and a spinning planet on a slightly eccentric, slightly inclined orbit.
    private const string Text = """
        BODY
        {
            id = 1
            mu = 1.1723328e18
            radius = 261600000
            soi = 1e15
            parent = 0
        }
        BODY
        {
            id = 2
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 1
            sma = 13599840256
            ecc = 0.01
            inc = 0.5
            lpe = 10
            lan = 20
            mna = 3.14
            epoch = 0
            rotPeriod = 21600
            rotPhase = 1.0
        }
        """;

    private static IReadOnlyList<BodyRecord> Bodies() => BodyCatalogueConfig.Parse(Text).ToList();

    private const double Deg = System.Math.PI / 180.0;

    [Fact]
    public void Elevation_is_periodic_over_a_day_and_bounded()
    {
        var bodies = Bodies();
        double min = 999, max = -999;
        for (var i = 0; i < 720; i++)
        {
            var el = SiteDaylight.SunElevationDegrees(bodies, 2, -0.0969 * Deg, -74.5577 * Deg, i * 30.0);
            Assert.InRange(el, -90.0, 90.0);
            min = System.Math.Min(min, el);
            max = System.Math.Max(max, el);
        }
        Assert.True(max > 60 && min < -60, $"expected a full day/night swing, got {min:F1}..{max:F1}");

        // One rotation later the sun has moved on by only the orbital drift: elevation nearly repeats.
        var e0 = SiteDaylight.SunElevationDegrees(bodies, 2, 0, 0, 1000);
        var e1 = SiteDaylight.SunElevationDegrees(bodies, 2, 0, 0, 1000 + 21600);
        Assert.InRange(System.Math.Abs(e0 - e1), 0, 1.0);
    }

    [Fact]
    public void Sub_solar_site_reads_plus_90_and_antipode_minus_90()
    {
        var bodies = Bodies();
        const double ut = 5000;
        var body = bodies.First(b => b.Id == 2);
        var pos = BodyPropagator.ComputePositions(bodies, ut);
        var toSun = (pos[1] - pos[2]).Normalized;
        var sunBodyFixed = BodyFixedFrame.FromInertial(toSun, body.RotationAngleAt(ut));
        var (lat, lon, _) = BodyFixedFrame.ToSpherical(sunBodyFixed);

        Assert.True(System.Math.Abs(SiteDaylight.SunElevationDegrees(bodies, 2, lat, lon, ut) - 90.0) < 1e-6);
        Assert.True(System.Math.Abs(SiteDaylight.SunElevationDegrees(bodies, 2, -lat, lon + System.Math.PI, ut) + 90.0) < 1e-6);
    }

    [Theory]
    [InlineData(30.0, true)]
    [InlineData(45.0, true)]
    [InlineData(10.0, false)]
    public void Next_ut_hits_target_with_the_requested_slope(double target, bool rising)
    {
        var bodies = Bodies();
        var lat = -0.0969 * Deg;
        var lon = -74.5577 * Deg;
        var ut = SiteDaylight.NextUtWithSunElevation(bodies, 2, lat, lon, 100, target, rising);
        Assert.True(ut >= 100);
        var el = SiteDaylight.SunElevationDegrees(bodies, 2, lat, lon, ut);
        Assert.True(System.Math.Abs(el - target) < 0.05, $"elevation {el:F4} vs target {target}");
        var before = SiteDaylight.SunElevationDegrees(bodies, 2, lat, lon, ut - 5);
        var after = SiteDaylight.SunElevationDegrees(bodies, 2, lat, lon, ut + 5);
        Assert.True(rising ? after > before : after < before);
    }

    [Fact]
    public void New_game_ut_puts_the_pad_sun_at_30_degrees_rising()
    {
        var bodies = Bodies();
        var ut = DemoFreePlaySession.ComputeNewGameUniversalTime(bodies, 2);
        var lat = DemoFreePlaySession.StockPadLatitudeDegrees * Deg;
        var lon = DemoFreePlaySession.StockPadLongitudeDegrees * Deg;
        Assert.InRange(ut, 0, 2 * 21600);
        var el = SiteDaylight.SunElevationDegrees(bodies, 2, lat, lon, ut);
        Assert.True(System.Math.Abs(el - DemoFreePlaySession.NewGameSunElevationDegrees) < 0.05, $"elevation {el:F4}");
        Assert.True(SiteDaylight.SunElevationDegrees(bodies, 2, lat, lon, ut + 10)
                    > SiteDaylight.SunElevationDegrees(bodies, 2, lat, lon, ut - 10));
    }

    [Fact]
    public void Body_without_rotation_period_throws()
    {
        var bodies = BodyCatalogueConfig.Parse(Text.Replace("rotPeriod = 21600", "")).ToList();
        Assert.Throws<InvalidOperationException>(() =>
            SiteDaylight.NextUtWithSunElevation(bodies, 2, 0, 0, 0, 30, true));
    }

    [Fact]
    public void A_world_created_at_the_daylight_time_spawns_its_pad_craft_at_that_time()
    {
        var bodies = BodyCatalogueConfig.Parse(Text).ToList();
        var start = DemoFreePlaySession.ComputeNewGameUniversalTime(bodies, 2);
        Assert.True(start > 0);
        var session = DemoFreePlaySession.Create(bodyId: 2, bodiesConfigText: Text, spawnOnPad: true, startUniversalTime: start);
        Assert.Equal(start, session.UniversalTime, 6);
        Assert.True(session.TryPrimaryPhys(out var phys, out _));
        Assert.Equal(start, phys.UniversalTime, 6);
        var el = SiteDaylight.SunElevationDegrees(
            session.World.Bodies, 2,
            DemoFreePlaySession.StockPadLatitudeDegrees * Deg, DemoFreePlaySession.StockPadLongitudeDegrees * Deg, session.UniversalTime);
        Assert.True(System.Math.Abs(el - DemoFreePlaySession.NewGameSunElevationDegrees) < 0.05, $"elevation {el:F4}");
    }

    [Fact]
    public void A_runway_spawn_faces_the_strip_whatever_the_start_time()
    {
        // Plan 219 regression: the strip direction is body-fixed, the spawn position inertial. At UT 0 the two frames
        // coincide, so a mix-up only shows once a world starts later, as the daylight start now does.
        var bodies = BodyCatalogueConfig.Parse(Text).ToList();
        var later = DemoFreePlaySession.ComputeNewGameUniversalTime(bodies, 2);
        var probe = DemoFreePlaySession.Create(bodyId: 2, bodiesConfigText: Text, spawnOnPad: true);
        var p = probe.PadBodyFixedPosition;
        var radialOut = p.Normalized;
        var east = Vec3.Cross(Vec3.UnitZ, radialOut).Normalized;
        var strip = (p + east * 1000.0).Normalized * p.Magnitude;

        Quat BodyFixedAttitude(double startUt)
        {
            var s = DemoFreePlaySession.Create(bodyId: 2, bodiesConfigText: Text, spawnOnPad: true,
                surfaceSpawnBodyFixed: strip, surfaceSpawnNoseBodyFixed: east, startUniversalTime: startUt);
            Assert.True(s.TryPrimaryPhys(out var phys, out var body));
            var theta = body.RotationAngleAt(s.UniversalTime);
            return (Quat.FromAxisAngle(Vec3.UnitZ, -theta) * s.EffectiveAttitude).Normalized;
        }

        var atZero = BodyFixedAttitude(0);
        var atLater = BodyFixedAttitude(later);
        foreach (var axis in new[] { Vec3.UnitX, Vec3.UnitY, Vec3.UnitZ })
        {
            var a = atZero.Rotate(axis);
            var b = atLater.Rotate(axis);
            Assert.True((a - b).Magnitude < 1e-6, $"axis {axis}: {a} at UT 0 vs {b} at UT {later:F0}");
        }
    }

}
