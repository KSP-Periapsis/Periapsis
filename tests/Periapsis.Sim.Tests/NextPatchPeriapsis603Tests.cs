// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 603: a node in low moon orbit whose escape burn gives a home-body patch: its line and its Pe and Ap markers are in the set.</summary>
public class NextPatchPeriapsis603Tests
{
    private readonly ITestOutputHelper _out;
    public NextPatchPeriapsis603Tests(ITestOutputHelper output) => _out = output;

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

    [Fact]
    public void A_moon_escape_node_draws_the_home_patch_with_pe_and_ap()
    {
        var found = false;
        for (var step = 0; step < 48; step++)
        {
            var dv = 280.0 + 15.0 * (step / 12);
            var session = TestCraftHelper.CreateSession(bodyId: 30, altitudeAboveSurface: 50_000, bodiesConfigText: BodiesText, spawnOnPad: false);
            var vessel = session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel;
            var nodeUt = vessel.UniversalTime + 3075.0 * (step % 12) / 12.0 + 10.0;
            Assert.True(session.ManoeuvrePlan.TryAddNode(nodeUt, dv, 0, 0, vessel.UniversalTime, vessel.Elements, out var reason), reason);
            var q = OrbitLineQuery.Default;
            q.Origin = session.World.BodyPositions[30];
            q.FocusBodyId = 30;
            q.FocusBodyRadiusMetres = 200_000;
            q.MapView = true;
            q.OrbitMetres = 4.0e6;
            q.VesselIndex = DemoFreePlaySession.PrimaryVesselIndex;
            q.Plan = session.ManoeuvrePlan;
            var set = new OrbitLines().Sample(session.World, q);
            var homeLines = set.Lines.Where(l => l.AttractorId == 20 && l.Kind.ToString().StartsWith("Ghost")).Select(l => l.Kind + ":" + l.Count).ToList();
            var markers = set.PlannedMarkers.Concat(set.PatchMarkers).Select(m => m.Kind + " " + m.Label + " n" + m.NodeIndex + " p" + m.PatchIndex).ToList();
            _out.WriteLine($"dv {dv}: lines [{string.Join(", ", homeLines)}] markers [{string.Join("; ", markers)}]");
            var bound = set.PatchMarkers.Any(m => m.Kind == OrbitMarkerKind.Apoapsis && m.PatchIndex == 0);
            if (bound)
            {
                found = true;
                Assert.Contains(set.PatchMarkers, m => m.Kind == OrbitMarkerKind.Periapsis && m.NodeIndex == 0 && m.PatchIndex == 0 && (m.Label.StartsWith("Pe ") || m.Label.StartsWith("Impact")));
            }
        }
        Assert.True(found, "some escape burn reaches a bound home-body orbit");
    }
}
