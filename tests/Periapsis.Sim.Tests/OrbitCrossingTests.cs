// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1585: the curve-to-curve nearest points of two orbits (the crossing), and the map's closest-approach markers placed there.</summary>
public sealed class OrbitCrossingTests
{
    private const double Mu = 3.5316e12;
    private const double Radius = 700_000.0;

    private static OrbitalElements Orbit(double sma, double ecc, double inc, double argument, double lan, double mean) =>
        new(sma, ecc, inc, argument, lan, mean, 0.0, 2);

    [Fact]
    public void A_circle_and_a_coplanar_ellipse_that_cross_have_two_crossings()
    {
        var vessel = Orbit(Radius, 0.0, 0.0, 0.0, 0.0, 0.0);
        var target = Orbit(Radius, 0.12, 0.0, 0.5, 0.0, 2.0);
        var found = OrbitCrossing.Find(Mu, vessel, target, 0.0);
        Assert.Equal(2, found.Count);
        Assert.All(found, c => Assert.True(c.CurveDistanceMetres < 100.0, "distance " + c.CurveDistanceMetres));
        Assert.True(found[0].VesselOffsetSeconds <= found[1].VesselOffsetSeconds);
    }

    [Fact]
    public void Inclined_circles_of_one_radius_cross_on_the_line_of_nodes()
    {
        var vessel = Orbit(Radius, 0.0, 0.0, 0.0, 0.0, 0.3);
        var target = Orbit(Radius, 0.0, 10.0 * System.Math.PI / 180.0, 0.0, 0.0, 1.0);
        var found = OrbitCrossing.Find(Mu, vessel, target, 0.0);
        Assert.Equal(2, found.Count);
        foreach (var c in found)
        {
            Assert.True(c.CurveDistanceMetres < 100.0);
            Assert.True(System.Math.Abs(c.VesselPoint.Z) < 100.0 || System.Math.Abs(c.VesselPoint.Y) < 100.0 || System.Math.Abs(c.VesselPoint.X) < 100.0);
        }
        // The two points are opposite each other.
        Assert.True(System.Math.Abs((found[0].VesselPoint + found[1].VesselPoint).Magnitude) < 1_000.0);
    }

    [Fact]
    public void A_near_crossing_reports_the_gap_at_the_nodes()
    {
        var vessel = Orbit(Radius, 0.0, 0.0, 0.0, 0.0, 0.0);
        var target = Orbit(Radius + 5_000.0, 0.0, 10.0 * System.Math.PI / 180.0, 0.0, 0.0, 2.5);
        var found = OrbitCrossing.Find(Mu, vessel, target, 0.0);
        Assert.NotEmpty(found);
        Assert.All(found, c => Assert.InRange(c.CurveDistanceMetres, 4_900.0, 5_100.0));
    }

    [Fact]
    public void Disjoint_coplanar_circles_report_their_radial_gap()
    {
        var vessel = Orbit(Radius, 0.0, 0.0, 0.0, 0.0, 0.0);
        var target = Orbit(Radius + 200_000.0, 0.0, 0.0, 0.0, 0.0, 1.0);
        var found = OrbitCrossing.Find(Mu, vessel, target, 0.0);
        Assert.NotEmpty(found);
        Assert.InRange(found[0].CurveDistanceMetres, 199_000.0, 201_000.0);
    }

    [Fact]
    public void Coplanar_circles_of_one_radius_give_zero_distance()
    {
        var vessel = Orbit(Radius, 0.0, 0.0, 0.0, 0.0, 0.0);
        var target = Orbit(Radius, 0.0, 0.0, 0.0, 0.0, 1.0);
        var found = OrbitCrossing.Find(Mu, vessel, target, 0.0);
        Assert.NotEmpty(found);
        Assert.True(found[0].CurveDistanceMetres < 100.0);
    }

    [Fact]
    public void An_open_orbit_has_no_crossing()
    {
        var vessel = Orbit(-Radius, 1.5, 0.0, 0.0, 0.0, 0.0);
        var target = Orbit(Radius, 0.0, 0.0, 0.0, 0.0, 1.0);
        Assert.Empty(OrbitCrossing.Find(Mu, vessel, target, 0.0));
    }

    [Fact]
    public void The_nearest_pair_matches_a_dense_brute_force_scan()
    {
        var vessel = Orbit(900_000.0, 0.25, 0.2, 1.0, 0.4, 0.0);
        var target = Orbit(1_100_000.0, 0.1, 0.5, 3.0, 1.2, 1.0);
        var found = OrbitCrossing.Find(Mu, vessel, target, 0.0);
        Assert.NotEmpty(found);
        var p1 = TwoBody.Period(Mu, vessel.SemiMajorAxis);
        var p2 = TwoBody.Period(Mu, target.SemiMajorAxis);
        const int n = 900;
        var a = new Periapsis.Sim.Math.Vec3[n];
        var b = new Periapsis.Sim.Math.Vec3[n];
        for (var i = 0; i < n; i++)
        {
            a[i] = TwoBody.StateFromElements(Mu, vessel, p1 * i / n).Position;
            b[i] = TwoBody.StateFromElements(Mu, target, p2 * i / n).Position;
        }
        var brute = double.MaxValue;
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
                brute = System.Math.Min(brute, (a[i] - b[j]).Magnitude);
        }
        var best = found.Min(c => c.CurveDistanceMetres);
        Assert.True(best <= brute + 1.0, "found " + best + " brute " + brute);
        Assert.True(best >= brute - 3_000.0, "found " + best + " brute " + brute);
    }

    private static DemoFreePlaySession SessionWithTarget(double smaFactor, double inclinationAdd, out RailsVessel own, out RailsVessel other)
    {
        var session = TestCraftHelper.CreateSession(spawnOnPad: false);
        own = session.World.Vessels[0].Vessel;
        var e = own.Elements;
        var elements = new OrbitalElements(e.SemiMajorAxis * smaFactor, e.Eccentricity, e.Inclination + inclinationAdd, e.ArgumentOfPeriapsis, e.LongitudeOfAscendingNode,
            e.MeanAnomaly + 1.7, e.Epoch, e.BodyRefId);
        other = new RailsVessel(own.DominantBodyId, elements, session.UniversalTime, "Probe");
        session.World.AddVessel(new WorldVessel(other, null));
        Assert.Null(session.SetTarget(session.World.Vessels.Count - 1));
        return session;
    }

    [Fact]
    public void The_map_markers_sit_at_the_crossing_when_the_orbits_nearly_cross()
    {
        var session = SessionWithTarget(1.002, 10.0 * System.Math.PI / 180.0, out var own, out var other);
        var markers = session.MapTargetApproaches;
        Assert.NotEmpty(markers);
        var mu = session.World.Bodies.First(b => b.Id == own.DominantBodyId).Mu;
        var period = TwoBody.Period(mu, other.Elements.SemiMajorAxis);
        foreach (var m in markers)
        {
            // The vessel marker is on the target's orbit to within the gap between the two (here a few km), wherever the target itself is.
            var nearest = double.MaxValue;
            for (var i = 0; i < 720; i++)
                nearest = System.Math.Min(nearest, (TwoBody.StateFromElements(mu, other.Elements, period * i / 720.0).Position - m.VesselPosition).Magnitude);
            Assert.True(nearest < 0.02 * other.Elements.SemiMajorAxis, "nearest " + nearest);
            // The target marker is where the target is when the vessel is there.
            var where = TwoBody.StateFromElements(mu, other.Elements, m.UniversalTime).Position;
            Assert.True((where - m.TargetPosition).Magnitude < 1.0);
            Assert.InRange(m.DistanceMetres / (m.VesselPosition - m.TargetPosition).Magnitude, 0.999, 1.001);
            Assert.True(m.UniversalTime >= session.UniversalTime);
        }
    }

    [Fact]
    public void Orbits_far_apart_keep_the_time_based_closest_approach()
    {
        var session = SessionWithTarget(1.6, 0.0, out _, out _);
        var map = session.MapTargetApproaches;
        var timeBased = session.TargetApproaches;
        Assert.Equal(timeBased.Count, map.Count);
        for (var i = 0; i < map.Count; i++)
            Assert.True(System.Math.Abs(map[i].UniversalTime - timeBased[i].UniversalTime) < 1e-6);
    }
}
