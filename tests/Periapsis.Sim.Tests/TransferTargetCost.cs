// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Diagnostics;
using Periapsis.Sim.Presentation;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

public class TransferTargetCost(ITestOutputHelper output)
{
    [Fact]
    public void Time_the_per_frame_reads_with_a_moon_target_and_a_planned_node()
    {
        var s = TestCraftHelper.CreateSession(bodyId: 20, altitudeAboveSurface: 200_000, bodiesConfigText: Bodies, spawnOnPad: false);
        Assert.Null(s.SetTargetBody(31));
        Assert.True(s.TryPlanHohmannTo(31, out var why, out _, out _), why);
        double Time(string name, Action a)
        {
            a();
            var sw = Stopwatch.StartNew();
            for (var i = 0; i < 200; i++) a();
            var ms = sw.Elapsed.TotalMilliseconds / 200;
            output.WriteLine(name + ": " + ms.ToString("F4") + " ms");
            return ms;
        }
        // The per-frame reads of the Transfer panel and the map are cache hits (plan 1190): well under a millisecond each.
        Assert.True(Time("GetTransferTargetStatus", () => s.GetTransferTargetStatus()) < 0.5);
        Assert.True(Time("GetEligibleHohmannTargets", () => s.GetEligibleHohmannTargets()) < 0.5);
        Assert.True(Time("SuggestedTransferTarget", () => s.SuggestedTransferTarget()) < 0.5);
        Assert.True(Time("MapTargetApproaches", () => { var x = s.MapTargetApproaches; }) < 0.5);
        Assert.True(Time("TargetApproaches", () => { var x = s.TargetApproaches; }) < 0.5);
        // At a warp rate the clock passes ApproachRefreshSeconds every frame; the time-driven look is held to the wall-time interval, so back to back frames are cache hits too.
        var stepAlone = Time("Step alone", () => s.Step(1.0 / 60.0, 5.0));
        var stepAndRead = Time("MapTargetApproaches at warp", () => { s.Step(1.0 / 60.0, 5.0); var x = s.MapTargetApproaches; });
        Assert.True(stepAndRead - stepAlone < 0.5, "the read adds " + (stepAndRead - stepAlone) + " ms");
        Time("TryPlanToTarget", () => { s.TryPlanToTarget(out _, out _, out _); s.ManoeuvrePlan.RemoveSelected(); });
    }

    private const string Bodies = """
        BODY
        {
            id = 10
            name = Star
            mu = 1e16
            radius = 700000
            soi = 1e14
            parent = 0
        }
        BODY
        {
            id = 20
            name = PlanetA
            mu = 1e12
            radius = 600000
            soi = 8e7
            parent = 10
            sma = 2e10
            ecc = 0.0
            inc = 0.0
            lpe = 0.0
            lan = 0.0
            mna = 0.0
            epoch = 0
        }
        BODY
        {
            id = 31
            name = MoonBeta
            mu = 1e8
            radius = 150000
            soi = 4e6
            parent = 20
            sma = 1e7
            ecc = 0.0
            inc = 0.0
            lpe = 0.0
            lan = 0.0
            mna = 0.5
            epoch = 0
        }
        """;
}
