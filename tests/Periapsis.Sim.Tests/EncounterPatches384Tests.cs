// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 384: the planned transfer's encounter patch in the map data (encounter, escape and closest-approach markers, later patches), the "Warp here" target of the
/// session, and the transfer tool's new lines. Synthetic bodies (a star, a home body with a moon of realistic proportions), no install needed.
/// </summary>
public class EncounterPatches384Tests
{
    private const int HomeId = 20;
    private const int MoonId = 30;
    private const double MoonRadius = 200_000.0;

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

    private static DemoFreePlaySession Session() =>
        TestCraftHelper.CreateSession(bodyId: HomeId, altitudeAboveSurface: 100_000, bodiesConfigText: BodiesText, spawnOnPad: false);

    private static OrbitLineQuery Query(DemoFreePlaySession session, int focusBodyId)
    {
        var home = session.World.Bodies.First(b => b.Id == HomeId);
        var q = OrbitLineQuery.Default;
        q.Origin = session.World.BodyPositions[HomeId];
        q.FocusBodyId = focusBodyId;
        q.FocusBodyRadiusMetres = home.EquatorialRadius ?? 0.0;
        q.HasCraftFocus = false;
        q.MapView = true;
        q.OrbitMetres = 4.0e7;
        q.VesselIndex = DemoFreePlaySession.PrimaryVesselIndex;
        q.Plan = session.ManoeuvrePlan;
        return q;
    }

    [Fact]
    public void A_planned_transfer_draws_the_encounter_patch_with_encounter_escape_and_closest_approach_markers()
    {
        var session = Session();
        Assert.True(session.TryPlanHohmannTo(MoonId, out var reason, out _, out _), reason);
        var plan = session.LastHohmannPlan!.Value;
        Assert.NotNull(plan.PredictedClosestApproachMetres);

        var set = new OrbitLines().Sample(session.World, Query(session, HomeId));

        // The planned patch about the moon is drawn.
        Assert.Contains(set.Lines, l => l.Kind == OrbitLineKind.GhostPatch && l.AttractorId == MoonId);

        var encounter = Assert.Single(set.PatchMarkers, m => m.Kind == OrbitMarkerKind.Encounter && m.NodeIndex == 0 && m.PatchIndex == 0);
        Assert.StartsWith("Encounter in ", encounter.Label);
        Assert.True(encounter.Ut > session.UniversalTime);

        // Closest approach: the planner's figure, as an altitude above the moon's surface, to 10 %.
        var pe = Assert.Single(set.PatchMarkers, m => m.Kind == OrbitMarkerKind.Periapsis && m.NodeIndex == 0 && m.PatchIndex == 0);
        var expected = plan.PredictedClosestApproachMetres!.Value - MoonRadius;
        Assert.True(System.Math.Abs(pe.AltitudeMetres - expected) < 0.1 * System.Math.Max(expected, 10_000.0), $"Pe altitude {pe.AltitudeMetres} vs {expected}");
        Assert.True(pe.Ut >= encounter.Ut, "the closest approach is after the entry");
        Assert.StartsWith("Pe ", pe.Label);

        // Both markers are on the patch: the encounter at its first point, the Pe at its radius from the patch centre.
        var patch = set.PickPaths.Single(p => p.Index == 1 && p.Points[0].AttractorId == MoonId);
        Assert.True((encounter.Position - (patch.Centre + patch.Points[0].Relative)).Magnitude < 1.0);
        Assert.True(System.Math.Abs((pe.Position - patch.Centre).Magnitude - (pe.AltitudeMetres + MoonRadius)) < 1.0);

        // Leaving: an Escape marker with a time after the closest approach; the path then goes on (a later patch about the home body).
        var escape = Assert.Single(set.PatchMarkers, m => m.Kind == OrbitMarkerKind.Escape && m.NodeIndex == 0 && m.PatchIndex == 0);
        Assert.True(escape.Ut > pe.Ut);
        Assert.StartsWith("Escape in ", escape.Label);
        Assert.Contains(set.Lines, l => l.Kind == OrbitLineKind.GhostPatchLater && l.AttractorId == HomeId);
        // A return into the home sphere is the moon's Escape, not an encounter of its own.
        Assert.DoesNotContain(set.PatchMarkers, m => m.Kind == OrbitMarkerKind.Encounter && m.PatchIndex == 1);
    }

    [Fact]
    public void With_the_moon_focused_its_patch_is_drawn_about_the_moon_where_it_is_now()
    {
        var session = Session();
        Assert.True(session.TryPlanHohmannTo(MoonId, out var reason, out _, out _), reason);
        var moonNow = session.World.BodyPositions[MoonId];

        var focused = new OrbitLines().Sample(session.World, Query(session, MoonId) with { Origin = moonNow });
        var patch = focused.PickPaths.Single(p => p.Index == 1 && p.Points[0].AttractorId == MoonId);
        // Centre is relative to the set's origin: zero, the moon itself.
        Assert.True(patch.Centre.Magnitude < 1.0, $"patch centre {patch.Centre.Magnitude} m from the focused moon");

        var home = new OrbitLines().Sample(session.World, Query(session, HomeId));
        var away = home.PickPaths.Single(p => p.Index == 1 && p.Points[0].AttractorId == MoonId);
        Assert.True((away.Centre - (moonNow - session.World.BodyPositions[HomeId])).Magnitude > 1.0e5, "unfocused, the patch is where the moon will be at the crossing, not where it is");
    }

    [Fact]
    public void Chained_patches_are_listed_in_order_with_their_conics()
    {
        var session = Session();
        Assert.True(session.TryPlanHohmannTo(MoonId, out var reason, out _, out _), reason);
        var states = session.ManoeuvrePlan.GetChainedStates(
            session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel, session.World.Bodies, session.World.BodyPositions, session.World.BodyVelocities)!;
        var segments = session.ManoeuvrePlan.GetChainedSegments(states, session.World.Bodies, session.World.BodyPositions, session.World.BodyVelocities, 400)!;
        var patches = segments[0].Patches;
        Assert.True(patches.Count >= 1);
        Assert.Equal(MoonId, patches[0].BodyId);
        Assert.True(patches[0].ExitUt is double exit && exit > patches[0].EntryUt);
        // Every patch starts where the one before ended.
        for (var k = 1; k < patches.Count; k++)
            Assert.True(System.Math.Abs(patches[k].EntryUt - patches[k - 1].ExitUt!.Value) < 1e-6);
        // The first patch's elements put the periapsis inside the sphere and above the surface (the planner aims it so).
        var moon = session.World.Bodies.First(b => b.Id == MoonId);
        Assert.True(PatchGeometry.TryPeriapsis(moon.Mu, patches[0], out var radius, out _, out _));
        Assert.InRange(radius, MoonRadius, moon.SphereOfInfluenceRadius);
    }

    [Fact]
    public void Warp_to_a_time_eases_down_and_stops_just_before_it()
    {
        var session = Session();
        var target = session.UniversalTime + 40_000.0;
        session.SetWarpTarget(target);
        Assert.NotNull(session.WarpTargetUt);

        var fastest = 0.0;
        var frames = 0;
        const double dt = 1.0 / 60.0;
        while (session.WarpTargetUt is not null && frames++ < 200_000)
        {
            var rate = session.ClampWarpRate(1000.0);
            fastest = System.Math.Max(fastest, rate);
            session.Step(dt * rate, rate);
            Assert.True(session.UniversalTime <= target, "the warp never passes the point");
        }

        Assert.Null(session.WarpTargetUt);
        Assert.True(fastest >= 500.0, $"the warp reached {fastest}x");
        var before = target - session.UniversalTime;
        Assert.InRange(before, 0.0, DemoFreePlaySession.WarpStopLeadSeconds + 1.0);
        Assert.Equal(1.0, session.ClampWarpRate(1.0), 6);
    }

    [Fact]
    public void A_warp_target_too_near_or_in_the_past_is_ignored_and_cancel_clears_it()
    {
        var session = Session();
        session.SetWarpTarget(session.UniversalTime + 2.0);
        Assert.Null(session.WarpTargetUt);
        session.SetWarpTarget(session.UniversalTime - 100.0);
        Assert.Null(session.WarpTargetUt);
        session.SetWarpTarget(session.UniversalTime + 5000.0);
        Assert.NotNull(session.WarpTargetUt);
        session.CancelWarpTarget();
        Assert.Null(session.WarpTargetUt);
    }

    [Fact]
    public void The_transfer_tool_lines_carry_the_plane_warning_and_the_closest_approach()
    {
        Assert.Equal("planes differ by 6.0°, correct later", TransferToolModel.PlaneWarning(6.0 * System.Math.PI / 180.0));
        Assert.Equal("", TransferToolModel.PlaneWarning(0.0));
        Assert.Equal("", TransferToolModel.ClosestApproachLine(null, MoonRadius));
        Assert.Equal("closest approach: 100.0 km above the surface", TransferToolModel.ClosestApproachLine(300_000.0, MoonRadius));
    }

    [Fact]
    public void The_session_keeps_the_plan_inclination_for_the_panel()
    {
        var session = Session();
        Assert.Null(session.LastHohmannPlan);
        Assert.True(session.TryPlanHohmannTo(MoonId, out var reason, out _, out _), reason);
        Assert.Equal(0.0, session.LastHohmannPlan!.Value.RelativeInclinationRadians, 3);
    }
}
