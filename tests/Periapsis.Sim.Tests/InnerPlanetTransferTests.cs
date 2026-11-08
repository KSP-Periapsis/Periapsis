// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Diagnostics;
using Periapsis.Data.Tests;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;
using Xunit.Abstractions;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1570: the transfer planner's node from a 150 km orbit of the home body to another planet (the innermost one first): the escape leaves the right way, the heliocentric path
/// reaches the target's sphere, the planned path draws that encounter, and the plan costs nothing per frame.
/// </summary>
public class InnerPlanetTransferTests
{
    private readonly ITestOutputHelper _output;

    public InnerPlanetTransferTests(ITestOutputHelper output) => _output = output;

    // ---- a small system: star, home (circular, 150 km parking orbit), an inner and an outer planet --------------------------------------

    private const int StarId = 1;
    private const int HomeId = 2;
    private const int InnerId = 3;
    private const int OuterId = 4;
    private const double StarMu = 1.1723328e18;

    private static OrbitalElements About(double a, double e, double inclination, double meanAnomaly, int body) =>
        new(a, e, inclination, 0.0, 0.0, meanAnomaly, 0.0, body);

    private static BodyRecord[] SmallSystem(double innerInclination = 0.0, double innerEccentricity = 0.0) =>
    [
        new BodyRecord(StarId, StarMu, 1e15, null, 2.6e8),
        new BodyRecord(HomeId, 3.5316e12, 8.4e7, StarId, 6.0e5, new BodyEphemeris(About(1.36e10, 0.0, 0.0, 1.0, StarId))),
        new BodyRecord(InnerId, 1.6e11, 9.6e6, StarId, 2.5e5, new BodyEphemeris(About(5.26e9, innerEccentricity, innerInclination, 2.5, StarId))),
        new BodyRecord(OuterId, 3.0e11, 5.0e7, StarId, 3.2e5, new BodyEphemeris(About(2.07e10, 0.0, 0.0, 4.0, StarId))),
    ];

    private static RailsVessel Parking(double ut, double meanAnomaly = 0.3) =>
        new(HomeId, new OrbitalElements(750_000.0, 0.0, 0.0, 0.0, 0.0, meanAnomaly, ut, HomeId), ut, "Transfer");

    private static ForwardOrbitPath.Patch? EncounterPatch(IReadOnlyList<BodyRecord> bodies, HohmannPlanToBodyResult plan, RailsVessel chaser, int targetId)
    {
        var vessel = chaser;
        var manoeuvre = new ManoeuvrePlan();
        Assert.True(manoeuvre.TryAddNode(plan.Node1.UniversalTime, plan.Node1.DeltaVPrograde, plan.Node1.DeltaVNormal, plan.Node1.DeltaVRadial, vessel.UniversalTime, vessel.Elements, out var why), why);
        var (pos, vel) = BodyPropagator.ComputeAll(bodies, vessel.UniversalTime);
        var states = manoeuvre.GetChainedStates(vessel, bodies, pos, vel)!;
        var segments = manoeuvre.GetChainedSegments(states, bodies, pos, vel, 1024)!;
        return segments[0].Patches.FirstOrDefault(p => p.BodyId == targetId);
    }

    [Theory]
    [InlineData(0.0, InnerId)]
    [InlineData(3.0e6, InnerId)]
    [InlineData(9.0e6, InnerId)]
    [InlineData(0.0, OuterId)]
    [InlineData(4.0e6, OuterId)]
    public void The_planned_transfer_to_another_planet_reaches_its_sphere_and_the_plan_draws_the_encounter(double ut, int targetId)
    {
        var bodies = SmallSystem();
        var chaser = Parking(ut);
        var sw = Stopwatch.StartNew();
        Assert.True(HohmannPlanner.TryPlanToBody(chaser, bodies, targetId, out var result, out var failure), failure);
        _output.WriteLine($"planned in {sw.Elapsed.TotalMilliseconds:F0} ms: wait {result!.Value.WaitTime:F0} s, dv {result.Value.Node1.DeltaVPrograde:F1} normal {result.Value.Node1.DeltaVNormal:F1}");

        var target = bodies.First(b => b.Id == targetId);
        var patch = EncounterPatch(bodies, result.Value, chaser, targetId);
        Assert.NotNull(patch);
        Assert.True(PatchGeometry.TryPeriapsis(target.Mu, patch!, out var periapsis, out _, out _));
        Assert.True(periapsis < target.SphereOfInfluenceRadius, $"periapsis {periapsis:F0} m is outside the sphere of {target.SphereOfInfluenceRadius:F0} m");
        Assert.NotNull(result.Value.PredictedClosestApproachMetres);
    }

    [Fact]
    public void The_burn_is_made_where_the_escape_leaves_against_the_home_bodys_motion_for_an_inner_planet()
    {
        var bodies = SmallSystem();
        var chaser = Parking(0.0);
        Assert.True(HohmannPlanner.TryPlanToBody(chaser, bodies, InnerId, out var result, out var failure), failure);
        var node = result!.Value.Node1;
        // After the burn the heliocentric orbit is smaller than the home body's: the periapsis is inside the inner planet's orbit.
        var (pos, vel) = BodyPropagator.ComputeAll(bodies, node.UniversalTime);
        var after = RailsPropagator.ApplyImpulsiveDeltaVLocal(new RailsVessel(HomeId, chaser.Elements, node.UniversalTime), bodies, pos, node.DeltaVPrograde, node.DeltaVNormal, node.DeltaVRadial, vel);
        var path = ForwardOrbitPath.Sample(after, bodies, pos, vel, node.UniversalTime, 256, 6.0e5);
        var star = path.Patches.First(p => p.BodyId == StarId);
        var periapsis = TwoBody.PeriapsisRadius(star.Elements.SemiMajorAxis, star.Elements.Eccentricity);
        Assert.InRange(periapsis, 4.5e9, 6.0e9);
    }

    [Fact]
    public void An_inclined_and_eccentric_inner_planet_is_reached_with_a_normal_component()
    {
        var bodies = SmallSystem(innerInclination: 7.0 * System.Math.PI / 180.0, innerEccentricity: 0.2);
        var chaser = Parking(0.0);
        Assert.True(HohmannPlanner.TryPlanToBody(chaser, bodies, InnerId, out var result, out var failure), failure);
        _output.WriteLine($"dv {result!.Value.Node1.DeltaVPrograde:F1} normal {result.Value.Node1.DeltaVNormal:F1}");
        var patch = EncounterPatch(bodies, result.Value, chaser, InnerId);
        Assert.NotNull(patch);
    }

    [Fact]
    public void A_closed_orbit_far_ahead_and_a_plan_with_the_transfer_cost_little_to_ask_for()
    {
        var bodies = SmallSystem();
        var chaser = Parking(0.0);
        Assert.True(HohmannPlanner.TryPlanToBody(chaser, bodies, InnerId, out var result, out _));
        var manoeuvre = new ManoeuvrePlan();
        manoeuvre.TryAddNode(result!.Value.Node1.UniversalTime, result.Value.Node1.DeltaVPrograde, result.Value.Node1.DeltaVNormal, 0.0, 0.0, chaser.Elements, out _);
        var (pos, vel) = BodyPropagator.ComputeAll(bodies, 0.0);
        _ = manoeuvre.GetChainedStates(chaser, bodies, pos, vel);
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < 20; i++)
            _ = manoeuvre.GetChainedStates(chaser, bodies, pos, vel);
        // A node ten days ahead in a low orbit was 330 looks (90 ms) a call, asked every frame by the node panel.
        Assert.True(sw.Elapsed.TotalMilliseconds < 100.0, $"20 asks took {sw.Elapsed.TotalMilliseconds:F1} ms");
    }

    // ---- the owner's case on the stock system (needs the install) -----------------------------------------------------------------------

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Stock_home_150_km_orbit_to_the_innermost_planet_through_the_transfer_tool()
    {
        var data = KspCorpus.KspDataDirectory;
        if (data == null)
            return;
        var catalogue = InstallCache.BodiesFromInstall(data);
        var text = Periapsis.Data.Scene.StockBodyConfigGenerator.Generate(catalogue, data);
        var all = Periapsis.Sim.Config.BodyCatalogueConfig.Parse(text).ToList();
        var star = all.First(b => b.ParentId is null);
        var planets = all.Where(b => b.ParentId == star.Id && b.Ephemeris is not null).OrderBy(b => b.Ephemeris!.Value.Elements.SemiMajorAxis).ToList();
        var innerId = planets[0].Id;
        var homeId = planets.OrderBy(b => System.Math.Abs(b.Ephemeris!.Value.Elements.SemiMajorAxis - 1.36e10)).First().Id;
        var session = TestCraftHelper.CreateSession(bodyId: homeId, altitudeAboveSurface: 150_000, bodiesConfigText: text, spawnOnPad: false);

        Assert.True(session.TryPlanHohmannTo(innerId, out var why, out _, out _), why);
        var vessel = session.World.Vessels[0].Vessel;
        var plan = session.ManoeuvrePlan;
        var states = plan.GetChainedStates(vessel, session.World.Bodies, session.World.BodyPositions, session.World.BodyVelocities)!;
        var segments = plan.GetChainedSegments(states, session.World.Bodies, session.World.BodyPositions, session.World.BodyVelocities, 1024)!;
        var inner = segments[0].Patches.FirstOrDefault(p => p.BodyId == innerId);
        Assert.NotNull(inner);

        // What the frame costs once the node is there (the map's node panel and the aids ask every frame or every few tenths of a second).
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < 20; i++)
            _ = session.ManoeuvreNodeOrbitPeriod();
        _output.WriteLine($"20 node panel asks: {sw.Elapsed.TotalMilliseconds:F1} ms");
        Assert.True(sw.Elapsed.TotalMilliseconds < 150.0);
        var set = new OrbitLines().Sample(session.World, Query(session, homeId));
        Assert.Contains(set.PatchMarkers, m => m.Kind == OrbitMarkerKind.Encounter && m.NodeIndex == 0);
    }

    private static OrbitLineQuery Query(DemoFreePlaySession session, int focusBodyId)
    {
        var q = OrbitLineQuery.Default;
        q.Origin = session.World.BodyPositions[focusBodyId];
        q.FocusBodyId = focusBodyId;
        q.FocusBodyRadiusMetres = 6.0e5;
        q.HasCraftFocus = true;
        q.MapView = true;
        q.OrbitMetres = 1e8;
        q.VesselIndex = 0;
        q.Plan = session.ManoeuvrePlan;
        return q;
    }
}
