// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 705: a manoeuvre node with no delta-v on a steep suborbital path must not make the apsis markers flicker.</summary>
public class ZeroNodeMarkers705Tests
{
    private readonly ITestOutputHelper _out;
    public ZeroNodeMarkers705Tests(ITestOutputHelper output) => _out = output;

    private static (DemoFreePlaySession Session, double Radius) Steep()
    {
        var session = TestCraftHelper.CreateSession(bodyId: 2);
        var body = session.World.Bodies.First(b => b.Id == 2);
        var radius = body.EquatorialRadius!.Value;
        var rAp = radius + 100_000;
        var rPe = 2_000.0; // deep inside the body: a nearly radial path
        var el = new OrbitalElements(0.5 * (rAp + rPe), (rAp - rPe) / (rAp + rPe), 0, 0, 0, 2.9, 0, body.Id);
        session.World.ReplaceVessel(0, new RailsVessel(body.Id, el, 0, "Suborbital"));
        return (session, radius);
    }

    private static OrbitLineQuery Query(DemoFreePlaySession s, double radius, double now)
    {
        var q = OrbitLineQuery.Default;
        q.Origin = s.World.BodyPositions[2];
        q.FocusBodyId = 2;
        q.FocusBodyRadiusMetres = radius;
        q.MapView = true;
        q.OrbitMetres = 4.0e6;
        q.VesselIndex = DemoFreePlaySession.PrimaryVesselIndex;
        q.Plan = s.ManoeuvrePlan;
        q.NowSeconds = now;
        return q;
    }

    private (int PlannedMax, int PlannedMin, int Frames) Run(double nodeDv, double jitter)
    {
        var (s, radius) = Steep();
        Assert.True(s.TryAddManoeuvreNodeAtUt(60, out var reason), reason);
        if (nodeDv != 0)
            s.SetManoeuvreNodeDeltaV(nodeDv, 0, 0);
        var lines = new OrbitLines();
        var body = s.World.Bodies.First(b => b.Id == 2);
        var max = 0;
        var min = int.MaxValue;
        for (var i = 0; i < 200; i++)
        {
            var v = s.World.Vessels[0].Vessel;
            var el = v.Elements with { SemiMajorAxis = v.Elements.SemiMajorAxis * (1.0 + jitter * ((i % 2) * 2 - 1)) };
            s.World.ReplaceVessel(0, new RailsVessel(body.Id, el, v.UniversalTime, "Suborbital"));
            var set = lines.Sample(s.World, Query(s, radius, i * 0.1));
            max = System.Math.Max(max, set.PlannedMarkers.Count);
            min = System.Math.Min(min, set.PlannedMarkers.Count);
            if (i < 6)
                _out.WriteLine($"frame {i}: planned {set.PlannedMarkers.Count} current {set.Markers.Count}");
        }
        return (max, min, 200);
    }

    [Fact]
    public void A_zero_delta_v_node_adds_no_planned_markers_even_while_the_elements_wobble()
    {
        var (max, min, _) = Run(0.0, 1e-5);
        _out.WriteLine($"zero dv: planned markers per frame {min}..{max}");
        Assert.Equal(0, max);
    }

    [Fact]
    public void A_node_with_delta_v_has_planned_markers_every_frame()
    {
        var (max, min, _) = Run(50.0, 1e-7);
        _out.WriteLine($"50 m/s: planned markers per frame {min}..{max}");
        Assert.True(min >= 1);
        Assert.Equal(max, min);
    }
}
