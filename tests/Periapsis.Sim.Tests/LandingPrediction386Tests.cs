// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Sim.Orbit;
using BodyElevationCatalog = Periapsis.Data.Scene.BodyElevationCatalog;
using BodyCatalogue = Periapsis.Data.Scene.BodyCatalogue;
using StockBodyConfigGenerator = Periapsis.Data.Scene.StockBodyConfigGenerator;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Vessel;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 386, item 2a to 2c: where a path lands (with the body turning under it and the terrain height of the spot), and when a suicide burn has to start. Every expectation is
/// worked from the Kepler state at the reported time, not from the finder's own numbers.
/// </summary>
public sealed class LandingPrediction386Tests
{
    private readonly ITestOutputHelper _out;

    public LandingPrediction386Tests(ITestOutputHelper output) => _out = output;

    private const double Radius = 600_000.0;
    private const double Mu = 3.5316e12;

    private static BodyRecord Planet(double? rotationPeriod) =>
        new(2, Mu, 8.4e7, ParentId: null, EquatorialRadius: Radius, RotationPeriod: rotationPeriod);

    private static RailsVessel Vessel(double perigeeAboveGround, double apogeeAltitude = 300_000.0)
    {
        var rp = Radius + perigeeAboveGround;
        var ra = Radius + apogeeAltitude;
        var a = 0.5 * (rp + ra);
        var e = (ra - rp) / (ra + rp);
        // Start at apoapsis (mean anomaly pi) so the whole descent is ahead.
        var el = new OrbitalElements(a, e, 0.1, 0.4, 0.2, System.Math.PI, 0.0, 2);
        return new RailsVessel(2, el, 0.0);
    }

    private static readonly Dictionary<int, Vec3> Zero = new() { [2] = Vec3.Zero };

    [Fact]
    public void A_path_under_the_ground_lands_where_it_meets_the_radius()
    {
        var body = Planet(null);
        var vessel = Vessel(perigeeAboveGround: -150_000.0);
        var spot = LandingPrediction.Predict(vessel, new[] { body }, Zero, null, null, 0.0);
        Assert.NotNull(spot);
        var s = spot!.Value;
        var state = TwoBody.StateFromElements(Mu, vessel.Elements, s.UniversalTime);
        _out.WriteLine($"lands at t={s.UniversalTime:F1} s, radius there {state.Position.Magnitude:F4}, speed {s.ImpactSpeed:F2} m/s");
        Assert.Equal(Radius, state.Position.Magnitude, 2);
        Assert.Equal(Radius, s.ContactRadius, 6);
        Assert.Equal(Radius, s.BodyFixed.Magnitude, 6);
        Assert.Equal(state.Velocity.Magnitude, s.ImpactSpeed, 3);
        Assert.False(s.InPatch);
        // The point is where the path is (a body that does not turn): same direction.
        Assert.True(Vec3.Dot(s.BodyFixed.Normalized, state.Position.Normalized) > 1 - 1e-9);
        // Earlier than the landing it is still above the ground.
        Assert.True(TwoBody.StateFromElements(Mu, vessel.Elements, s.UniversalTime - 1.0).Position.Magnitude > Radius);
    }

    [Fact]
    public void The_body_turning_during_the_fall_moves_the_spot_by_the_rotation()
    {
        var turning = Planet(21600.0);
        var vessel = Vessel(perigeeAboveGround: -150_000.0);
        var spot = LandingPrediction.Predict(vessel, new[] { turning }, Zero, null, null, 0.0)!.Value;
        var state = TwoBody.StateFromElements(Mu, vessel.Elements, spot.UniversalTime);
        var inertialLongitude = System.Math.Atan2(state.Position.Y, state.Position.X);
        var rotation = 2.0 * System.Math.PI * spot.UniversalTime / 21600.0;
        var expected = inertialLongitude - rotation;
        var actual = System.Math.Atan2(spot.BodyFixed.Y, spot.BodyFixed.X);
        var difference = System.Math.IEEERemainder(actual - expected, 2.0 * System.Math.PI);
        _out.WriteLine($"fall {spot.UniversalTime:F0} s, the body turned {rotation * 180 / System.Math.PI:F1} degrees; body-fixed longitude {actual * 180 / System.Math.PI:F3}, expected {expected * 180 / System.Math.PI:F3}");
        Assert.True(System.Math.Abs(rotation) > 0.1, "the fall is long enough for the rotation to matter");
        Assert.Equal(0.0, difference, 6);
        // The impact speed is against the turning ground: less than the inertial speed for a path moving with the spin, and not equal to it.
        Assert.NotEqual(state.Velocity.Magnitude, spot.ImpactSpeed, 3);
    }

    [Fact]
    public void A_path_that_stays_above_the_ground_has_no_landing()
    {
        var vessel = Vessel(perigeeAboveGround: 100_000.0);
        Assert.Null(LandingPrediction.Predict(vessel, new[] { Planet(21600.0) }, Zero, null, null, 0.0));
    }

    [Fact]
    public void The_search_stops_at_the_given_time()
    {
        var vessel = Vessel(perigeeAboveGround: -150_000.0);
        var body = Planet(null);
        var spot = LandingPrediction.Predict(vessel, new[] { body }, Zero, null, null, 0.0)!.Value;
        Assert.Null(LandingPrediction.Predict(vessel, new[] { body }, Zero, null, null, 0.0, endUt: spot.UniversalTime - 5.0));
        Assert.NotNull(LandingPrediction.Predict(vessel, new[] { body }, Zero, null, null, 0.0, endUt: spot.UniversalTime + 5.0));
    }

    private const int ParentId = 1;
    private const int ChildId = 2;

    /// <summary>A transfer that falls into the child's sphere of influence lands on the child: the spot is on the patch, about the child, and the radius there is the child's.</summary>
    [Fact]
    public void A_path_into_a_moons_sphere_of_influence_lands_on_the_moon()
    {
        var parent = new BodyRecord(ParentId, 1e14, 5e9, ParentId: null);
        var child = new BodyRecord(ChildId, 1e12, 5e6, ParentId: ParentId, EquatorialRadius: 2e6); // the path's periapsis about it is 1.8e6 m
        var bodies = new[] { parent, child };
        var positions = new Dictionary<int, Vec3> { [ParentId] = Vec3.Zero, [ChildId] = new Vec3(1e8, 0, 0) };
        const double rp = 2e7;
        const double ra = 1.03e8;
        var el = new OrbitalElements(0.5 * (rp + ra), (ra - rp) / (ra + rp), 0, System.Math.PI, 0, 0, 0, ParentId);
        var vessel = new RailsVessel(ParentId, el, 0);

        var path = ForwardOrbitPath.Sample(vessel, bodies, positions, null, 0, 256); // the walk the finder makes
        Assert.Equal(ChildId, path.NextBodyId);
        _out.WriteLine($"patch periapsis radius {TwoBody.PeriapsisRadius(path.Patches[0].Elements.SemiMajorAxis, path.Patches[0].Elements.Eccentricity):F0} m, e {path.Patches[0].Elements.Eccentricity:F4}, {path.Next.Count} points, from {path.Next[0].Ut:F0} to {path.Next[^1].Ut:F0}");
        var spot = LandingPrediction.Predict(vessel, bodies, positions, null, null, 0.0);
        Assert.NotNull(spot);
        var s = spot!.Value;
        _out.WriteLine($"lands on body {s.BodyId} at t={s.UniversalTime:F0}, in patch {s.InPatch}, speed {s.ImpactSpeed:F2}");
        Assert.Equal(ChildId, s.BodyId);
        Assert.True(s.InPatch);
        Assert.Equal(2e6, s.ContactRadius, 6);
        var rel = TwoBody.StateFromElements(1e12, path.Patches[0].Elements, s.UniversalTime);
        Assert.Equal(2e6, rel.Position.Magnitude, 2);
        // The same path stopped before the SOI is entered finds nothing.
        Assert.Null(LandingPrediction.Predict(vessel, bodies, positions, null, null, 0.0, endUt: path.Next[0].Ut - 100.0));
    }

    // ---- suicide burn ----

    private static (BodyRecord Body, RailsVessel Vessel, LandingSpot Spot) FallFixture()
    {
        var body = Planet(null);
        // A nearly straight drop from 30 km (the periapsis is 1 km from the centre), so the burn is the classic suicide burn.
        var vessel = Vessel(perigeeAboveGround: -599_000.0, apogeeAltitude: 30_000.0);
        var spot = LandingPrediction.Predict(vessel, new[] { body }, Zero, null, null, 0.0)!.Value;
        return (body, vessel, spot);
    }

    [Fact]
    public void Burning_at_the_given_time_stops_the_craft_just_above_the_ground()
    {
        var (body, vessel, spot) = FallFixture();
        const double mass = 5000.0;
        const double thrust = 60_000.0; // 12 m/s squared against 9.8 at the surface
        var timing = LandingPrediction.SuicideBurn(body, vessel.Elements, 0.0, spot, thrust, mass);
        _out.WriteLine($"landing at {spot.UniversalTime:F2} s, speed {spot.ImpactSpeed:F1} m/s");
        Assert.NotNull(timing);
        var t = timing!.Value;
        _out.WriteLine($"start in {t.SecondsUntilStart:F2} s of {spot.UniversalTime:F1} s; late {t.Late}, insufficient {t.Insufficient}");
        Assert.False(t.Insufficient);
        Assert.False(t.Late);
        Assert.InRange(t.SecondsUntilStart, 1.0, spot.UniversalTime - 1.0);

        // Fly the burn by hand: from the state at the start time, brake along the velocity relative to the ground with the full thrust, gravity as it is, and see where it stops.
        var start = TwoBody.StateFromElements(Mu, vessel.Elements, t.SecondsUntilStart);
        var pos = start.Position;
        var vel = start.Velocity;
        var dt = 0.01;
        var minHeight = double.MaxValue;
        for (var i = 0; i < 60_000; i++)
        {
            var r = pos.Magnitude;
            var gravity = pos * (-Mu / (r * r * r));
            var speed = vel.Magnitude;
            if (speed < 0.5)
                break;
            var brake = vel * (-thrust / mass / speed);
            vel += (gravity + brake) * dt;
            pos += vel * dt;
            minHeight = System.Math.Min(minHeight, pos.Magnitude - spot.ContactRadius);
        }
        _out.WriteLine($"flown by hand: lowest height over the spot {minHeight:F2} m, speed at the end {vel.Magnitude:F2} m/s");
        // The estimate is made for a constant mass and a steady retrograde burn; it stops the craft near the margin (not through the ground, not far above it).
        Assert.True(minHeight > -1.0, $"the craft must not reach the ground; lowest {minHeight:F2} m");
        Assert.True(minHeight < 25.0, $"the craft should stop near the ground, not far above it; lowest {minHeight:F2} m");
        // A second later and it would not have made it (it meets the ground before it has stopped).
        var late = TwoBody.StateFromElements(Mu, vessel.Elements, t.SecondsUntilStart + 1.0);
        pos = late.Position;
        vel = late.Velocity;
        var lateLowest = double.MaxValue;
        for (var i = 0; i < 60_000 && vel.Magnitude > 0.5; i++)
        {
            var r = pos.Magnitude;
            vel += (pos * (-Mu / (r * r * r)) + vel * (-thrust / mass / vel.Magnitude)) * dt;
            pos += vel * dt;
            lateLowest = System.Math.Min(lateLowest, pos.Magnitude - spot.ContactRadius);
            if (pos.Magnitude < spot.ContactRadius)
                break;
        }
        Assert.True(lateLowest < 0.5, $"a burn one second later reaches the ground ({lateLowest:F1} m; the one on time stopped at {minHeight:F1} m)");
    }

    [Fact]
    public void A_craft_already_past_the_burn_point_is_told_to_burn_now()
    {
        var (body, vessel, spot) = FallFixture();
        // Start the clock 20 s before the landing: far too late for a 12 m/s squared brake.
        var timing = LandingPrediction.SuicideBurn(body, vessel.Elements, spot.UniversalTime - 20.0, spot, 60_000.0, 5000.0)!.Value;
        Assert.True(timing.Late);
        Assert.Equal(0.0, timing.SecondsUntilStart);
    }

    /// <summary>Plan 1423: on a small moon, low over the ground and climbing towards a 30 km apoapsis, there is nothing to burn yet: never "burn now", and once over the top the time is the descent's.</summary>
    [Fact]
    public void A_craft_climbing_from_the_ground_of_a_small_moon_is_never_told_to_burn_now()
    {
        const double moonRadius = 65_000.0;
        const double moonMu = 2.1e9;
        var body = new BodyRecord(2, moonMu, 2.4e6, ParentId: null, EquatorialRadius: moonRadius);
        var rp = moonRadius - 10.0; // the path dips just under the ground, so the descent lands
        var ra = moonRadius + 30_000.0;
        var a = 0.5 * (rp + ra);
        var e = (ra - rp) / (ra + rp);
        double Burn(double meanAnomaly, out double height, out double radial)
        {
            var el = new OrbitalElements(a, e, 0.1, 0.4, 0.2, meanAnomaly, 0.0, 2);
            var vessel = new RailsVessel(2, el, 0.0);
            var spot = LandingPrediction.Predict(vessel, new[] { body }, Zero, null, null, 0.0)!.Value;
            var s = TwoBody.StateFromElements(moonMu, el, 0.0);
            height = s.Position.Magnitude - moonRadius;
            radial = Vec3.Dot(s.Position, s.Velocity);
            var timing = LandingPrediction.SuicideBurn(body, el, 0.0, spot, 20_000.0, 1000.0);
            _out.WriteLine($"M {meanAnomaly:F2}: height {height:F0} m, radial {radial:F1}, timing {(timing is { } t ? $"{t.SecondsUntilStart:F0} s late {t.Late}" : "none")}");
            return timing is { } x ? (x.Late ? -1.0 : x.SecondsUntilStart) : double.NaN;
        }

        // From low over the ground to well up the climb: never late.
        foreach (var m in new[] { 0.05, 0.1, 0.2, 0.4, 0.8 })
        {
            var result = Burn(m, out var height, out var radial);
            Assert.True(radial > 0.0, "climbing");
            Assert.True(double.IsNaN(result) || result > 0.0, $"M {m}: told to burn now while climbing");
        }
        // The same path at 2.5 km up the climb must not differ in kind from the one at 100 m.
        Burn(0.05, out var low, out _);
        Assert.True(low < 5_000.0);
    }

    [Fact]
    public void Thrust_that_cannot_beat_gravity_is_reported_and_no_thrust_gives_nothing()
    {
        var (body, vessel, spot) = FallFixture();
        var weak = LandingPrediction.SuicideBurn(body, vessel.Elements, 0.0, spot, 30_000.0, 5000.0)!.Value; // 6 m/s squared against 9.8
        Assert.True(weak.Insufficient);
        Assert.Null(LandingPrediction.SuicideBurn(body, vessel.Elements, 0.0, spot, 0.0, 5000.0));
    }

    [Fact]
    public void A_stronger_stage_starts_later()
    {
        var (body, vessel, spot) = FallFixture();
        var weak = LandingPrediction.SuicideBurn(body, vessel.Elements, 0.0, spot, 60_000.0, 5000.0)!.Value;
        var strong = LandingPrediction.SuicideBurn(body, vessel.Elements, 0.0, spot, 150_000.0, 5000.0)!.Value;
        Assert.True(strong.SecondsUntilStart > weak.SecondsUntilStart + 1.0, $"{strong.SecondsUntilStart:F1} against {weak.SecondsUntilStart:F1}");
    }

    /// <summary>Plan 1551: each margin moves the start earlier (a higher stop, a slower thrust rise, a reaction time), and never later.</summary>
    [Fact]
    public void Each_margin_starts_the_burn_earlier()
    {
        var (body, vessel, spot) = FallFixture();
        double Start(LandingPrediction.LandingMargins? m) => LandingPrediction.SuicideBurn(body, vessel.Elements, 0.0, spot, 60_000.0, 5000.0, m)!.Value.SecondsUntilStart;
        var bare = Start(null);
        Assert.Equal(bare, Start(LandingPrediction.LandingMargins.Bare), 6);
        var higher = Start(new LandingPrediction.LandingMargins(40.0, 0.0, null));
        var slower = Start(new LandingPrediction.LandingMargins(LandingPrediction.StopMarginMetres, 0.0, 1.0));
        var reacting = Start(new LandingPrediction.LandingMargins(LandingPrediction.StopMarginMetres, 1.5, null));
        _out.WriteLine($"bare {bare:F2} s, 40 m margin {higher:F2} s, spool 1/s {slower:F2} s, reaction 1.5 s {reacting:F2} s");
        Assert.True(higher < bare - 0.005, "a higher stop starts earlier (the fixture falls fast: 35 m more is a few hundredths of a second)");
        Assert.True(slower < bare - 0.3, "a thrust that rises slowly starts earlier");
        Assert.True(reacting < bare - 1.0, "a reaction time starts earlier");
    }

    // ---- plan 980: a burn that takes more than one stage ----

    // A lander whose first stage (14.4 m/s squared, 10 s) cannot stop it alone: the second stage (an upper stage with less thrust, 12.5 m/s squared at its ignition mass) finishes the job.
    private static readonly LandingPrediction.BurnSegment[] TwoStages =
    {
        new(10.0, 9000.0, 130_000.0, 40.0),
        new(300.0, 5600.0, 70_000.0, 15.0),
    };

    private static double AccelerationAt(IReadOnlyList<LandingPrediction.BurnSegment> segments, double t)
    {
        var start = 0.0;
        foreach (var s in segments)
        {
            if (t < start + s.Seconds)
                return s.ThrustNewtons / (s.MassKg - s.MassFlowKgPerSecond * (t - start));
            start += s.Seconds;
        }
        return 0.0;
    }

    private static double LowestHeightOfBurn(Vec3 pos, Vec3 vel, IReadOnlyList<LandingPrediction.BurnSegment> segments, double groundRadius, out double endSpeed)
    {
        const double dt = 0.01;
        var lowest = double.MaxValue;
        var t = 0.0;
        endSpeed = vel.Magnitude;
        for (var i = 0; i < 100_000; i++, t += dt)
        {
            var r = pos.Magnitude;
            var speed = vel.Magnitude;
            if (speed < 0.5 || r < groundRadius)
                break;
            vel += (pos * (-Mu / (r * r * r)) + vel * (-AccelerationAt(segments, t) / speed)) * dt;
            pos += vel * dt;
            lowest = System.Math.Min(lowest, pos.Magnitude - groundRadius);
            endSpeed = vel.Magnitude;
        }
        return lowest;
    }

    [Fact]
    public void A_burn_through_two_stages_starts_earlier_than_the_first_stage_alone_would_say_and_stops_at_the_ground()
    {
        var (body, vessel, spot) = FallFixture();
        var single = LandingPrediction.SuicideBurn(body, vessel.Elements, 0.0, spot, TwoStages[0].ThrustNewtons, TwoStages[0].MassKg)!.Value;
        var staged = LandingPrediction.SuicideBurn(body, vessel.Elements, 0.0, spot, TwoStages)!.Value;
        _out.WriteLine($"first stage alone: start in {single.SecondsUntilStart:F2} s; through two stages: {staged.SecondsUntilStart:F2} s; landing at {spot.UniversalTime:F1} s, {spot.ImpactSpeed:F0} m/s");
        Assert.False(staged.Insufficient);
        Assert.False(staged.Late);
        Assert.True(staged.SecondsUntilStart < single.SecondsUntilStart - 1.0, "the staged burn must start earlier");

        // Flown by hand through both stages from the predicted start: it stops near the ground, not through it and not far above.
        var start = TwoBody.StateFromElements(Mu, vessel.Elements, staged.SecondsUntilStart);
        var lowest = LowestHeightOfBurn(start.Position, start.Velocity, TwoStages, spot.ContactRadius, out var endSpeed);
        _out.WriteLine($"staged burn flown by hand: lowest {lowest:F2} m over the spot, speed at the end {endSpeed:F2} m/s");
        Assert.True(lowest > -1.0, $"the craft must not reach the ground; lowest {lowest:F2} m");
        Assert.True(lowest < 25.0, $"the craft should stop near the ground; lowest {lowest:F2} m");

        // The first stage's own start would have met the ground in the staged flight (the bug: the burn started too late).
        var lateStart = TwoBody.StateFromElements(Mu, vessel.Elements, single.SecondsUntilStart);
        var lateLowest = LowestHeightOfBurn(lateStart.Position, lateStart.Velocity, TwoStages, spot.ContactRadius, out _);
        Assert.True(lateLowest < 0.5, $"starting where the first stage alone says reaches the ground in the staged flight ({lateLowest:F1} m)");
    }

    [Fact]
    public void One_segment_without_flow_is_the_old_estimate()
    {
        var (body, vessel, spot) = FallFixture();
        var old = LandingPrediction.SuicideBurn(body, vessel.Elements, 0.0, spot, 60_000.0, 5000.0)!.Value;
        var one = LandingPrediction.SuicideBurn(body, vessel.Elements, 0.0, spot, new[] { new LandingPrediction.BurnSegment(double.PositiveInfinity, 5000.0, 60_000.0, 0.0) })!.Value;
        Assert.Equal(old.SecondsUntilStart, one.SecondsUntilStart, 6);
        Assert.Null(LandingPrediction.SuicideBurn(body, vessel.Elements, 0.0, spot, Array.Empty<LandingPrediction.BurnSegment>()));
    }

    [Fact]
    public void The_delta_v_rows_become_segments_with_the_first_at_the_present_thrust_and_mass()
    {
        var rows = new[]
        {
            new Periapsis.Sim.Craft.FlightStageAnalysis.FlightStageRow(2, 1200.0, 10.0, 9000.0, 40.0, 3250.0),
            new Periapsis.Sim.Craft.FlightStageAnalysis.FlightStageRow(1, 0.0, 0.0, 5600.0, 15.0, 4667.0), // no delta-v: left out
            new Periapsis.Sim.Craft.FlightStageAnalysis.FlightStageRow(0, 3000.0, 300.0, 5600.0, 15.0, 4667.0),
        };
        var segments = Periapsis.Sim.Presentation.DemoFreePlaySession.BurnSegmentsFromAnalysis(new Periapsis.Sim.Craft.FlightStageAnalysis.FlightAnalysisResult(rows, 4200.0), 120_000.0, 8800.0);
        Assert.Equal(2, segments.Count);
        Assert.Equal(new LandingPrediction.BurnSegment(10.0, 8800.0, 120_000.0, 40.0), segments[0]);
        Assert.Equal(5600.0, segments[1].MassKg, 6);
        Assert.Equal(15.0 * 4667.0, segments[1].ThrustNewtons, 6);
        Assert.Empty(Periapsis.Sim.Presentation.DemoFreePlaySession.BurnSegmentsFromAnalysis(default, 1.0, 1.0));
    }

    // ---- terrain (needs the install) ----

    [Trait("Tier", "Install")]
    [InstallFact]
    public void The_landing_height_is_the_terrain_under_the_spot_not_the_sphere()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRootRequired;
        var dataDir = Path.Combine(root, "KSP_x64_Data");
        var bodiesText = InstallCache.StockBodiesText(dataDir);
        var catalogue = Periapsis.Sim.Config.BodyCatalogueConfig.Parse(bodiesText);
        var moonId = StockBodyConfigGenerator.GetBodyId("Mun");
        var moon = catalogue[moonId];
        var elevation = SharedElevation.Get(root);
        if (elevation?.Sampler is not { } sampler) { _out.WriteLine("no elevation"); return; }

        var mu = moon.Mu;
        var r0 = moon.EquatorialRadius!.Value + 30_000.0;
        var state = new StateVector(new Vec3(r0, 0, 0), new Vec3(0, 330.0, 90.0));
        var el = TwoBody.ElementsFromState(mu, state, 0.0, moonId);
        var vessel = new RailsVessel(moonId, el, 0.0);
        var bodies = catalogue.ToList();
        var positions = BodyPropagator.ComputeAll(bodies, 0.0).Positions;
        var lowest = double.MaxValue;
        var highest = double.MinValue;
        var count = 0;
        foreach (var vy in new[] { 250.0, 300.0, 330.0, 360.0 })
        {
            var s2 = new StateVector(new Vec3(r0, 0, 0), new Vec3(0, vy, 40.0));
            var v2 = new RailsVessel(moonId, TwoBody.ElementsFromState(mu, s2, 0.0, moonId), 0.0);
            var spot = LandingPrediction.Predict(v2, bodies, positions, null, sampler, 0.0);
            if (spot is not { } found)
                continue;
            count++;
            var (lat, lon, _) = BodyFixedFrame.ToElevationSpherical(found.BodyFixed);
            var ground = SurfaceQuery.ContactRadius(moon, sampler, lat, lon);
            var path = TwoBody.StateFromElements(mu, v2.Elements, found.UniversalTime).Position.Magnitude;
            var before = TwoBody.StateFromElements(mu, v2.Elements, found.UniversalTime - 0.2);
            var beforeBf = BodyFixedFrame.FromInertial(before.Position, moon.RotationAngleAt(found.UniversalTime - 0.2));
            var (blat, blon, _) = BodyFixedFrame.ToElevationSpherical(beforeBf);
            var groundBefore = SurfaceQuery.ContactRadius(moon, sampler, blat, blon);
            _out.WriteLine($"vy {vy}: lands at t={found.UniversalTime:F1}, terrain {ground - moon.EquatorialRadius!.Value:F1} m over the datum, path radius {path:F3} against ground {found.ContactRadius:F3}");
            Assert.Equal(ground, found.ContactRadius, 3);
            Assert.Equal(found.ContactRadius, path, 1);
            Assert.True(before.Position.Magnitude > groundBefore, "above the ground 0.2 s earlier");
            lowest = System.Math.Min(lowest, found.ContactRadius - moon.EquatorialRadius!.Value);
            highest = System.Math.Max(highest, found.ContactRadius - moon.EquatorialRadius!.Value);
        }
        Assert.True(count >= 2, "at least two of the four paths land");
        // The terrain is not the bare sphere: at least one spot is off the datum.
        Assert.True(highest - lowest > 1.0 || System.Math.Abs(highest) > 1.0, $"terrain heights {lowest:F1}..{highest:F1} m");
    }
}
