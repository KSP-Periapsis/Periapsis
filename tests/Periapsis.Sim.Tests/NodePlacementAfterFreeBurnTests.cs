// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1370: a node can be placed on the drawn path at once after a hand-flown burn (no node flown), with no wait for a warp.</summary>
[Trait("Tier", "Slow")]
public class NodePlacementAfterFreeBurnTests
{
    private readonly ITestOutputHelper _out;
    public NodePlacementAfterFreeBurnTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void A_node_can_be_placed_on_the_picked_path_every_frame_after_a_hand_burn()
    {
        var s = PlannedPathDuringBurn705Tests.Session();
        s.TryPrimaryPhys(out var phys, out _);
        s.SetPrimaryAttitude(Periapsis.Sim.Physics.FlightControls.LookRotation(phys.Velocity, phys.Position));
        var lines = new OrbitLines();
        var failures = 0;
        var checkedFrames = 0;
        for (var i = 0; i < 1200; i++)
        {
            var throttle = i < 200 ? 1.0 : 0.0;
            s.SetControls(s.CurrentControls with { Throttle = throttle, StageRequested = i == 0 });
            s.Step(0.05);
            var set = lines.Sample(s.World, PlannedPathDuringBurn705Tests.Query(s, s.IsThrusting, i * 0.05, pinned: false));
            var own = set.PickPaths.FirstOrDefault(p => p.Index == 0);
            if (own is null || own.Points.Count < 2)
            {
                failures++;
                _out.WriteLine($"frame {i}: no pick path");
                continue;
            }
            if (i < 190 || i % 10 != 0)
                continue;
            checkedFrames++;
            var ok = s.TryAddManoeuvreNodeAtUt(s.UniversalTime + 600.0, out var reason);
            if (!ok)
            {
                failures++;
                _out.WriteLine($"frame {i}: refused: {reason}");
            }
            else
            {
                s.ManoeuvrePlan.RemoveSelected();
            }
        }
        _out.WriteLine($"{checkedFrames} placements, {failures} failures");
        Assert.Equal(0, failures);
    }
}
