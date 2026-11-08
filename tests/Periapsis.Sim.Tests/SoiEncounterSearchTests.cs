// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1558: a path that passes a small moon deep inside its sphere of influence (58 km from its centre, the approach 45 degrees out of the moon's plane) has an encounter, found however the samples
/// fall and however long the clock steps; and the sampled path is spaced by how much it turns, so the stretched far end of a long ellipse is not left to a few straight segments.
/// </summary>
public class SoiEncounterSearchTests
{
    private const int StarId = 1;
    private const int HomeId = 2;
    private const int MoonId = 3;
    private const int BigMoonId = 4;
    private const double HomeMu = 3.5316e12;
    private const double MoonMu = 6.5e10;
    private const double MoonOrbit = 4.3e7;
    private const double MoonSoi = 2.2e6;
    private static readonly Vec3 HomeCentre = new(1.0e9, 4.0e8, 0.0);

    private static BodyRecord[] Bodies() => new[]
    {
        new BodyRecord(StarId, 1.17e18, 1e15, null, 2.6e8),
        new BodyRecord(HomeId, HomeMu, 8.4e7, StarId, 600_000.0, new BodyEphemeris(new OrbitalElements(1.35e10, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, StarId))),
        new BodyRecord(MoonId, MoonMu, MoonSoi, HomeId, 200_000.0, new BodyEphemeris(new OrbitalElements(MoonOrbit, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, HomeId))),
        new BodyRecord(BigMoonId, 6.5e11, 6.0e6, HomeId, 4.0e5, new BodyEphemeris(new OrbitalElements(2.0e7, 0.0, 0.0, 0.0, 0.0, 1.0, 0.0, HomeId))),
    };

    private static Dictionary<int, Vec3> Positions() => new() { [StarId] = Vec3.Zero, [HomeId] = HomeCentre, [MoonId] = HomeCentre, [BigMoonId] = HomeCentre };

    /// <summary>A conic about the home body that is <paramref name="missMetres"/> from the small moon's centre at <paramref name="te"/>, closing at 200 m/s, 45 degrees out of the moon's plane.</summary>
    private static OrbitalElements Encounter(IReadOnlyList<BodyRecord> bodies, double te, double missMetres)
    {
        Assert.True(TargetApproach.TryBodyRelative(bodies, HomeId, MoonId, te, out var position, out var velocity));
        var radial = position.Normalized;
        var along = velocity.Normalized;
        var closing = 200.0 * (along * (-System.Math.Cos(System.Math.PI / 4.0)) + Vec3.UnitZ * System.Math.Sin(System.Math.PI / 4.0));
        return TwoBody.ReelementiseAbout(HomeMu, new StateVector(position + radial * missMetres, velocity + closing), te, HomeId);
    }

    [Theory]
    [InlineData(16)]
    [InlineData(40)]
    [InlineData(1024)]
    public void A_path_58_km_from_the_small_moon_has_an_encounter_whatever_the_sampling(int samples)
    {
        var bodies = Bodies();
        const double te = 2.0e6;
        var elements = Encounter(bodies, te, 258_000.0); // 58 km above the moon's 200 km radius, as the owner's map read
        var found = 0;
        for (var k = 0; k < 12; k++)
        {
            var start = te - 4.0e5 + 2.5e4 * k;
            var vessel = new RailsVessel(HomeId, elements, start);
            var path = ForwardOrbitPath.Sample(vessel, bodies, Positions(), null, start, samples, 600_000.0);
            Assert.Equal(MoonId, path.NextBodyId);
            if (samples >= 40)
            {
                Assert.NotEmpty(path.Patches);
                Assert.Equal(MoonId, path.Patches[0].BodyId);
            }
            // The walk ends where the moon's sphere is entered: a few hours before the closest approach.
            var last = path.Current[path.Current.Count - 1].Ut;
            Assert.InRange(last, te - 2.5e4, te);
            found++;
        }
        Assert.Equal(12, found);
    }

    [Fact]
    public void A_path_that_misses_the_small_moons_sphere_has_no_encounter()
    {
        var bodies = Bodies();
        const double te = 2.0e6;
        var elements = Encounter(bodies, te, 5.0e6);
        for (var k = 0; k < 6; k++)
        {
            var start = te - 4.0e5 + 5.0e4 * k;
            var path = ForwardOrbitPath.Sample(new RailsVessel(HomeId, elements, start), bodies, Positions(), null, start, 40, 600_000.0);
            Assert.NotEqual(MoonId, path.NextBodyId);
        }
    }

    [Fact]
    public void The_larger_moon_is_still_met_at_the_same_sampling_as_before()
    {
        var bodies = Bodies();
        const double te = 1.0e6;
        Assert.True(TargetApproach.TryBodyRelative(bodies, HomeId, BigMoonId, te, out var position, out var velocity));
        var closing = 150.0 * velocity.Normalized * -1.0;
        var elements = TwoBody.ReelementiseAbout(HomeMu, new StateVector(position + position.Normalized * 1.0e6, velocity + closing), te, HomeId);
        var start = te - 1.5e5;
        var path = ForwardOrbitPath.Sample(new RailsVessel(HomeId, elements, start), bodies, Positions(), null, start, 180, 600_000.0);
        Assert.Equal(BigMoonId, path.NextBodyId);
    }

    [Fact]
    public void A_long_clock_jump_still_enters_the_small_moons_sphere_and_is_deflected_by_it()
    {
        var bodies = Bodies();
        const double te = 2.0e6;
        var elements = Encounter(bodies, te, 258_000.0);
        var start = te - 1.0e5;
        double Final(bool moonInTheWay)
        {
            var list = moonInTheWay ? bodies : new[] { bodies[0], bodies[1] };
            var world = new SimWorld(list, Positions(), start);
            world.AddVessel(new RailsVessel(HomeId, elements, start));
            // One jump past the whole crossing (it lasts about 22,000 s): the moon is behind the craft at the end.
            world.AdvanceRails(2.0e5, 60.0);
            Assert.Equal(HomeId, world.Vessels[0].Vessel.DominantBodyId);
            return world.Vessels[0].Vessel.Elements.SemiMajorAxis;
        }
        var deflected = Final(moonInTheWay: true);
        var straight = Final(moonInTheWay: false);
        Assert.True(System.Math.Abs(deflected - straight) > 1.0e-3 * straight, $"no deflection: {deflected} against {straight}");
    }

    /// <summary>Plan 1569: a craft inside the small moon's sphere, leaving it after about an hour, then carried on for a day and a quarter.</summary>
    private static (double Sma, double Ecc, int Body) LeaveTheMoon(bool oneJump, double total, double outwardSpeed)
    {
        var bodies = Bodies();
        const double start = 1.0e6;
        Assert.True(TargetApproach.TryBodyRelative(bodies, HomeId, MoonId, start, out var moonPosition, out var moonVelocity));
        // Leaves against the moon's own motion, so the craft's speed about the home body is low and it stays in the home body's sphere.
        var back = moonVelocity.Normalized * -1.0;
        var elements = TwoBody.ReelementiseAbout(MoonMu, new StateVector(moonPosition.Normalized * 1.0e6, back * outwardSpeed + Vec3.UnitZ * (0.1 * outwardSpeed)), start, MoonId);
        var world = new SimWorld(bodies, Positions(), start);
        world.AddVessel(new RailsVessel(MoonId, elements, start));
        if (oneJump)
        {
            world.AdvanceRails(total, 60.0);
        }
        else
        {
            for (var t = 0.0; t < total - 1e-6; t += 60.0)
                world.AdvanceRails(60.0, 60.0);
        }
        var v = world.Vessels[0].Vessel;
        return (v.Elements.SemiMajorAxis, v.Elements.Eccentricity, v.DominantBodyId);
    }

    [Theory]
    [InlineData(450.0, 6.0e4)]
    [InlineData(450.0, 1.2e5)]
    [InlineData(800.0, 1.2e5)]
    public void A_craft_that_leaves_the_small_moons_sphere_inside_one_long_jump_ends_on_the_orbit_small_steps_give(double outwardSpeed, double total)
    {
        var jump = LeaveTheMoon(oneJump: true, total, outwardSpeed);
        var steps = LeaveTheMoon(oneJump: false, total, outwardSpeed);
        Assert.Equal(HomeId, steps.Body);
        Assert.Equal(HomeId, jump.Body);
        Assert.InRange(System.Math.Abs(jump.Sma - steps.Sma) / System.Math.Abs(steps.Sma), 0.0, 0.01);
        Assert.InRange(System.Math.Abs(jump.Ecc - steps.Ecc), 0.0, 0.01);
    }

    [Fact]
    public void Points_follow_the_turning_of_a_long_ellipse_including_the_stretched_far_end()
    {
        var bodies = new[]
        {
            new BodyRecord(StarId, 1.17e18, 1e15, null, 2.6e8),
            new BodyRecord(HomeId, HomeMu, 8.4e7 * 100.0, StarId, 600_000.0, new BodyEphemeris(new OrbitalElements(1.35e10, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, StarId))),
        };
        // e 0.95, periapsis 1,000 km: apoapsis about 39,000 km.
        var elements = new OrbitalElements(2.0e7, 0.95, 0.3, 0.0, 0.0, 0.0, 0.0, HomeId);
        var vessel = new RailsVessel(HomeId, elements, 0.0);
        const int samples = 200;
        var path = ForwardOrbitPath.Sample(vessel, bodies, new Dictionary<int, Vec3> { [StarId] = Vec3.Zero, [HomeId] = HomeCentre }, null, 0.0, samples, 0.0);
        Assert.Equal(samples, path.Current.Count);
        var maxTurn = 0.0;
        var nearApoapsis = 0;
        var nearPeriapsis = 0;
        var period = TwoBody.Period(HomeMu, elements.SemiMajorAxis);
        for (var i = 1; i < path.Current.Count; i++)
        {
            var a = TwoBody.StateFromElements(HomeMu, elements, path.Current[i - 1].Ut).Velocity.Normalized;
            var b = TwoBody.StateFromElements(HomeMu, elements, path.Current[i].Ut).Velocity.Normalized;
            maxTurn = System.Math.Max(maxTurn, System.Math.Acos(System.Math.Clamp(a.X * b.X + a.Y * b.Y + a.Z * b.Z, -1.0, 1.0)));
            var r = path.Current[i].Relative.Magnitude;
            if (r > 0.8 * 2.0e7 * 1.95)
                nearApoapsis++;
            if (r < 2.0e7 * 0.15)
                nearPeriapsis++;
        }
        // Even steps in true anomaly turn 0.6 rad a step at the far end (checked by hand at e 0.95); spaced by turning, no step turns more than a few times the average (2 pi over 200).
        Assert.True(maxTurn < 0.09, $"largest turn between neighbours {maxTurn} rad");
        Assert.True(nearApoapsis >= 10, $"only {nearApoapsis} points near apoapsis");
        Assert.True(nearPeriapsis >= 5, $"only {nearPeriapsis} points near periapsis");
        Assert.True(period > 0);
    }
}
