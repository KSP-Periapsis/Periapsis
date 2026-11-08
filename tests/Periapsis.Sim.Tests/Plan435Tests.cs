// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Tests;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 435: the patch arcs of a transfer reach their periapsis, a hyperbolic path takes manoeuvre nodes, a body target's closest approach is hidden by an encounter and measured to the surface,
/// and the home body's own solar orbit is left out of its local view. (The drag cadence and the held burn bar are measured by the harness: <c>manoeuvre</c> with
/// <c>PERIAPSIS_DV_DRAG_DIRECT=1</c> and <c>burnbands</c>.)
/// </summary>
public class Plan435Tests
{
    private const int StockHomeId = 5;
    private const int StockMoonId = 6;

    private const int HomeId = 20;
    private const int MoonId = 30;

    private const string BodiesText = """
        BODY
        {
            id = 10
            name = Star
            mu = 1.17e18
            radius = 2.6e8
            soi = 1e15
            parent = 0
        }
        BODY
        {
            id = 20
            name = Home
            mu = 3.5316e12
            radius = 600000
            soi = 8.4e7
            parent = 10
            sma = 1.35e10
            ecc = 0.0
            inc = 0.0
            lpe = 0.0
            lan = 0.0
            mna = 0.0
            epoch = 0
            rotPeriod = 21600
        }
        BODY
        {
            id = 30
            name = Moon
            mu = 6.5138e10
            radius = 200000
            soi = 2.43e6
            parent = 20
            sma = 1.2e7
            ecc = 0.0
            inc = 0.0
            lpe = 0.0
            lan = 0.0
            mna = 1.7
            epoch = 0
        }
        """;

    private readonly ITestOutputHelper _output;

    public Plan435Tests(ITestOutputHelper output) => _output = output;

    private static DemoFreePlaySession Session() =>
        TestCraftHelper.CreateSession(bodyId: HomeId, altitudeAboveSurface: 100_000, bodiesConfigText: BodiesText, spawnOnPad: false);

    private static IReadOnlyList<BodyRecord>? LoadBodies()
    {
        var data = KspCorpus.KspDataDirectory;
        if (data == null)
            return null;
        var catalogue = InstallCache.BodiesFromInstall(data);
        return BodyCatalogueConfig.Parse(Periapsis.Data.Scene.StockBodyConfigGenerator.Generate(catalogue, data)).ToList();
    }

    [Trait("Tier", "Install")]
    [InstallTheory]
    [InlineData(256)]
    [InlineData(2048)]
    public void A_transfers_patch_arcs_reach_the_periapsis_they_are_marked_with(int samples)
    {
        var bodies = LoadBodies();
        if (bodies == null)
            return;
        var home = bodies.First(b => b.Id == StockHomeId);
        var rp = home.EquatorialRadius!.Value + 100e3;
        var el = new OrbitalElements(rp, 0.0, 0.0, 0.7, 0.3, 2.0, 0, StockHomeId);
        var vessel = new RailsVessel(StockHomeId, el, 123456.0);
        Assert.True(HohmannPlanner.TryPlanToBody(vessel, bodies, StockMoonId, out var result, out var failure), failure);
        var node = result!.Value.Node1;
        var (pos, vel) = BodyPropagator.ComputeAll(bodies, node.UniversalTime);
        var after = RailsPropagator.ApplyImpulsiveDeltaVLocal(new RailsVessel(StockHomeId, el, node.UniversalTime), bodies, pos, node.DeltaVPrograde, node.DeltaVNormal, node.DeltaVRadial, vel);
        var path = ForwardOrbitPath.Sample(after, bodies, pos, vel, node.UniversalTime, samples, home.EquatorialRadius!.Value);
        Assert.True(path.Patches.Count >= 2, "the encounter, then the patch home after the escape");
        foreach (var p in path.Patches)
        {
            var body = bodies.First(b => b.Id == p.BodyId);
            var ok = PatchGeometry.TryPeriapsis(body.Mu, p, out var peR, out var peUt, out _);
            _output.WriteLine($"{samples}: patch about body {p.BodyId}: {p.Points.Count} points to UT {p.Points[^1].Ut:F0}, periapsis {(ok ? $"{peR / 1000:F0} km at UT {peUt:F0}" : "none")}");
            // Before plan 435 the captured patch home ended half a period after its entry, 28000 s short of its periapsis: the marker floated off the end of the line.
            if (ok)
                Assert.True(peUt <= p.Points[^1].Ut + 1.0, $"patch about body {p.BodyId}: periapsis at {peUt:F0} but the arc ends at {p.Points[^1].Ut:F0}");
        }
    }

    [Fact]
    public void A_hyperbolic_path_takes_a_node_until_it_leaves_the_sphere_of_influence_and_the_chain_is_built()
    {
        var session = Session();
        var hyperbola = new OrbitalElements(-2_000_000.0, 1.5, 0.0, 0.0, 0.0, 0.0, session.UniversalTime, HomeId);
        session.World.ReplaceVessel(0, new RailsVessel(HomeId, hyperbola, session.UniversalTime, "Flyby"));
        var now = session.UniversalTime;
        Assert.True(session.TryAddManoeuvreNodeAtUt(now + 600.0, out var reason), reason);
        Assert.Single(session.ManoeuvrePlan.Nodes);
        var vessel = session.World.Vessels[0].Vessel;
        var states = session.ManoeuvrePlan.GetChainedStates(vessel, session.World.Bodies, session.World.BodyPositions, session.World.BodyVelocities);
        Assert.NotNull(states);
        var segments = session.ManoeuvrePlan.GetChainedSegments(states!, session.World.Bodies, session.World.BodyPositions, session.World.BodyVelocities, 48);
        Assert.NotNull(segments);
        Assert.True(segments![0].Current.Count >= 2);

        // Not in the past (with the reason said). Plan 1562: a time past the edge of the sphere of influence is on the next patch (an orbit of the star), so it is taken.
        Assert.False(session.TryAddManoeuvreNodeAtUt(now - 10.0, out var past));
        Assert.Contains("past", past);
        Assert.Single(session.ManoeuvrePlan.Nodes);
        Assert.True(session.TryAddManoeuvreNodeAtUt(now + 1.0e9, out var late), late);
        Assert.Equal(2, session.ManoeuvrePlan.Nodes.Count);

        // The default placement (no time given) works on the open path as well.
        var second = Session();
        second.World.ReplaceVessel(0, new RailsVessel(HomeId, hyperbola, second.UniversalTime, "Flyby"));
        Assert.True(second.TryAddManoeuvreNode(10.0, 0.0, 0.0, out var defaultReason), defaultReason);
    }

    [Fact]
    public void A_body_targets_closest_approach_is_measured_to_its_surface_and_hidden_when_the_path_meets_its_sphere_of_influence()
    {
        // A path that stays well inside the moon's orbit: no encounter, so the closest approach shows, to the surface.
        var session = Session();
        var inside = new OrbitalElements(3_500_000.0, 0.4, 0.0, 0.0, 0.0, 0.0, session.UniversalTime, HomeId);
        session.World.ReplaceVessel(0, new RailsVessel(HomeId, inside, session.UniversalTime, "Low"));
        Assert.Null(session.SetTargetBody(MoonId));
        var shown = session.MapTargetApproaches;
        Assert.NotEmpty(shown);
        Assert.Equal(200_000.0, shown[0].SurfaceOffsetMetres);
        Assert.Equal(shown[0].DistanceMetres - 200_000.0, shown[0].LabelDistanceMetres, 3);

        // The same vessel at every phase of an ellipse out to the moon: wherever it does meet the sphere, the map's list is empty.
        var met = 0;
        for (var k = 0; k < 90; k++)
        {
            var s = Session();
            var elements = new OrbitalElements(6_650_000.0, 0.895, 0.0, 0.0, 0.0, k * 2.0 * System.Math.PI / 90.0, s.UniversalTime, HomeId);
            var vessel = new RailsVessel(HomeId, elements, s.UniversalTime, "Transfer");
            s.World.ReplaceVessel(0, vessel);
            Assert.Null(s.SetTargetBody(MoonId));
            var path = ForwardOrbitPath.Sample(vessel, s.World.Bodies, s.World.BodyPositions, s.World.BodyVelocities, s.UniversalTime, 128, 600_000.0);
            if (path.NextBodyId == MoonId)
            {
                met++;
                Assert.Empty(s.MapTargetApproaches);
            }
        }
        _output.WriteLine($"{met} of 90 phases meet the moon's sphere of influence");
        Assert.True(met > 0, "no phase of the test ellipse meets the moon: the test did not exercise the rule");
    }

    [Fact]
    public void The_focused_planets_own_solar_orbit_shows_at_the_system_scale_only()
    {
        const int Star = OrbitLines.StarBodyId;
        // The home body (a planet) focused in the map, zoomed in to its own system: its orbit round the star is a line through it, so it is not drawn.
        Assert.Equal(0f, OrbitLines.BodyOrbitAlpha(OrbitLodTier.Soi, true, 5, Star, 5, 5, false, 100.0, out _));
        Assert.Equal(0f, OrbitLines.BodyOrbitAlpha(OrbitLodTier.Close, true, 5, Star, 5, 5, true, 100.0, out _));
        // A moon focused: its parent's orbit is the one through the view.
        Assert.Equal(0f, OrbitLines.BodyOrbitAlpha(OrbitLodTier.Soi, true, 5, Star, 6, 5, false, 100.0, out _));
        // At the system scale it is drawn, and other planets' orbits always are.
        Assert.Equal(1f, OrbitLines.BodyOrbitAlpha(OrbitLodTier.System, true, 5, Star, 5, 5, false, 100.0, out _));
        Assert.Equal(1f, OrbitLines.BodyOrbitAlpha(OrbitLodTier.Soi, true, 8, Star, 5, 5, false, 100.0, out _));
    }
}
