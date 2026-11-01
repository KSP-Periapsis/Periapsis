// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 738: launch windows from a landed craft to a vessel in orbit.</summary>
public class PadRendezvous738Tests
{
    private const double Mu = 3.5316e12;
    private const double R = 600000.0;
    private const double Period = 21600.0;
    private static readonly double Omega = 2.0 * System.Math.PI / Period;

    private static OrbitalElements Orbit(double altitude, double inclinationDegrees, double lanDegrees, double meanAnomalyDegrees) =>
        new(R + altitude, 0.0, inclinationDegrees * System.Math.PI / 180.0, 0.0, lanDegrees * System.Math.PI / 180.0, meanAnomalyDegrees * System.Math.PI / 180.0, 0.0, 1);

    private static Vec3 Site(double latitudeDegrees, double longitudeDegrees)
    {
        var lat = latitudeDegrees * System.Math.PI / 180.0;
        var lon = longitudeDegrees * System.Math.PI / 180.0;
        return new Vec3(R * System.Math.Cos(lat) * System.Math.Cos(lon), R * System.Math.Cos(lat) * System.Math.Sin(lon), R * System.Math.Sin(lat));
    }

    private static Vec3 Turned(Vec3 v, double angle) =>
        new(System.Math.Cos(angle) * v.X - System.Math.Sin(angle) * v.Y, System.Math.Sin(angle) * v.X + System.Math.Cos(angle) * v.Y, v.Z);

    private static double Wrap(double a) => System.Math.Atan2(System.Math.Sin(a), System.Math.Cos(a));

    private static PadRendezvous.Options Defaults => PadRendezvous.DefaultsFor(Mu, R, Period);

    [Fact]
    public void Equatorial_target_from_an_equatorial_site_is_always_in_plane()
    {
        var r = PadRendezvous.Compute(Mu, R, Period, Site(0, 10), 0.0, Orbit(100000, 0, 0, 90), Defaults)!.Value;
        Assert.True(r.InPlane);
        Assert.True(System.Math.Abs(r.PlaneOffsetRadians) < 1e-9);
        Assert.Null(r.NextNorthbound);
        Assert.Null(r.NextSouthbound);
    }

    [Fact]
    public void In_plane_launch_meets_the_target_at_insertion()
    {
        var options = Defaults;
        var target = Orbit(100000, 0, 0, 90);
        var r = PadRendezvous.Compute(Mu, R, Period, Site(0, 10), 0.0, target, options)!.Value;
        var best = r.Best!.Value;
        Assert.True(r.BestMeetsPhase);
        Assert.True(System.Math.Abs(best.PhaseErrorRadians) < 1e-6);
        // Independent check: the site's longitude at launch plus the downrange is where the target is at launch plus the ascent.
        var siteAngle = System.Math.Atan2(Turned(Site(0, 10), Omega * best.UniversalTime).Y, Turned(Site(0, 10), Omega * best.UniversalTime).X);
        var targetPos = TwoBody.StateFromElements(Mu, target, best.UniversalTime + options.AscentSeconds).Position;
        var targetAngle = System.Math.Atan2(targetPos.Y, targetPos.X);
        Assert.True(System.Math.Abs(Wrap(targetAngle - siteAngle - options.DownrangeRadians)) < 1e-6);
    }

    [Fact]
    public void Inclined_target_gives_two_windows_half_a_day_apart_from_an_equatorial_site()
    {
        var r = PadRendezvous.Compute(Mu, R, Period, Site(0, 30), 0.0, Orbit(100000, 40, 20, 0), Defaults)!.Value;
        Assert.False(r.InPlane);
        var north = r.NextNorthbound!.Value;
        var south = r.NextSouthbound!.Value;
        var gap = System.Math.Abs(north.UniversalTime - south.UniversalTime);
        Assert.True(System.Math.Abs(gap - Period / 2.0) < 1.0, "gap " + gap);
        // The site is in the plane at both: its offset from the plane is zero.
        var state = TwoBody.StateFromElements(Mu, Orbit(100000, 40, 20, 0), 0.0);
        var h = Vec3.Cross(state.Position, state.Velocity);
        h = h * (1.0 / h.Magnitude);
        foreach (var w in new[] { north, south })
            Assert.True(System.Math.Abs(Vec3.Dot(Turned(Site(0, 30), Omega * w.UniversalTime), h)) < 1.0);
    }

    [Fact]
    public void Windows_repeat_every_sidereal_day_and_the_plane_offset_now_is_the_angle_to_the_plane()
    {
        var target = Orbit(100000, 40, 20, 0);
        var site = Site(10, 30);
        var first = PadRendezvous.Compute(Mu, R, Period, site, 0.0, target, Defaults)!.Value;
        var later = PadRendezvous.Compute(Mu, R, Period, Turned(site, Omega * Period * 0.25), Period * 0.25, target, Defaults)!.Value;
        Assert.True(System.Math.Abs(first.NextNorthbound!.Value.UniversalTime - later.NextNorthbound!.Value.UniversalTime) < 1e-3 ||
                    System.Math.Abs(first.NextNorthbound.Value.UniversalTime + Period - later.NextNorthbound.Value.UniversalTime) < 1e-3 ||
                    System.Math.Abs(first.NextNorthbound.Value.UniversalTime - Period - later.NextNorthbound.Value.UniversalTime) < 1e-3);
        var state = TwoBody.StateFromElements(Mu, target, 0.0);
        var h = Vec3.Cross(state.Position, state.Velocity);
        h = h * (1.0 / h.Magnitude);
        var expected = System.Math.Asin(Vec3.Dot(site, h) / site.Magnitude);
        Assert.True(System.Math.Abs(first.PlaneOffsetRadians - expected) < 1e-9);
    }

    [Fact]
    public void A_site_further_from_the_equator_than_the_plane_reaches_has_no_window()
    {
        var r = PadRendezvous.Compute(Mu, R, Period, Site(60, 0), 0.0, Orbit(100000, 30, 0, 0), Defaults)!.Value;
        Assert.Null(r.NextNorthbound);
        Assert.Null(r.NextSouthbound);
        Assert.Null(r.Best);
    }

    [Fact]
    public void Phase_now_matches_the_propagated_positions()
    {
        var target = Orbit(100000, 0, 0, 100);
        var r = PadRendezvous.Compute(Mu, R, Period, Site(0, 20), 0.0, target, Defaults)!.Value;
        var expected = 100.0 - 20.0;
        Assert.True(System.Math.Abs(r.PhaseNowRadians * 180.0 / System.Math.PI - expected) < 1e-6);
        // The phase the ascent needs: downrange minus what the target flies during the ascent.
        var options = Defaults;
        var n = System.Math.Sqrt(Mu / System.Math.Pow(R + 100000, 3));
        Assert.True(System.Math.Abs(r.PhaseNeededRadians - Wrap(options.DownrangeRadians - n * options.AscentSeconds)) < 1e-6);
    }

    [Fact]
    public void Plan831_now_comes_only_within_seconds_of_the_crossing()
    {
        var options = Defaults;
        var target = Orbit(160000, 0, 0, 90);
        var best = PadRendezvous.Compute(Mu, R, Period, Site(0, 10), 0.0, target, options)!.Value.Best!.Value;
        foreach (var lead in new[] { 90.0, 59.0, 5.0, 0.0, -5.0 })
        {
            var ut = best.UniversalTime - lead;
            var site = Turned(Site(0, 10), Omega * ut);
            var r = PadRendezvous.Compute(Mu, R, Period, site, ut, target, options)!.Value;
            var wait = r.Best!.Value.UniversalTime - ut;
            if (lead >= 5.0)
                Assert.True(System.Math.Abs(wait - lead) < 1e-3, "lead " + lead + " wait " + wait);
            else if (lead == 0.0)
                Assert.True(System.Math.Abs(wait) < 1e-3, "wait " + wait);
            else
                Assert.True(wait > 100.0, "lead " + lead + " wait " + wait); // just missed: the next crossing is a synodic period away
        }
    }

    [Fact]
    public void Plan831_the_assumed_downrange_is_13_degrees_more_than_before_the_owner_calibration()
    {
        var degrees = Defaults.DownrangeRadians * 180.0 / System.Math.PI;
        Assert.InRange(degrees, 72.0 + 12.0, 72.0 + 14.0);
    }

    [Fact]
    public void A_target_that_grazes_the_ground_gives_nothing()
    {
        Assert.Null(PadRendezvous.Compute(Mu, R, Period, Site(0, 0), 0.0, new OrbitalElements(R + 50000, 0.5, 0, 0, 0, 0, 0, 1), Defaults));
    }
}
