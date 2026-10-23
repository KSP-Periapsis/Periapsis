// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 546: the ambient figures' wander (<see cref="AmbientWalker"/>) and the sorting of a kind's clips (<see cref="AmbientClipSet"/>).</summary>
public class AmbientWalkerTests
{
    private static readonly string[] MechanicClips =
    {
        "idle", "idle_a", "idle_b", "push_a_start", "push_a_mid", "push_a_end", "wkC_forward01", "wkC_run01",
    };

    private static AmbientClipSet Clips(params string[] names) => AmbientClipSet.From(names, _ => 1.0);

    [Fact]
    public void ClipSet_SortsWalkIdlesAndJobs()
    {
        var set = Clips(MechanicClips);
        Assert.Equal("wkC_forward01", set.Walk);
        Assert.Equal("idle", set.Rest);
        Assert.Equal(3, set.Idles.Count);
        var job = Assert.Single(set.Jobs);
        Assert.Equal("push_a_start", job.Start);
        Assert.Equal("push_a_mid", job.Loop);
        Assert.Equal("push_a_end", job.End);
        Assert.DoesNotContain(set.Idles, a => a.Loop.StartsWith("wkC_"));
    }

    [Fact]
    public void ClipSet_ALugDrillerWalksWithItsOwnClip_AndASingleWorkClipIsAJob()
    {
        var set = Clips("idle", "idle_a", "left_drill_a", "wkC_lugDrill_right_forward01", "wkC_run01");
        Assert.Equal("wkC_lugDrill_right_forward01", set.Walk);
        var job = Assert.Single(set.Jobs);
        Assert.Equal("left_drill_a", job.Loop);
        Assert.Null(job.Start);
    }

    [Fact]
    public void Walker_VisitsEveryWaypointInOrder_AtTheScriptsSpeed()
    {
        var route = new List<(double X, double Z)> { (10, 0), (10, 10), (0, 10), (0, 0) };
        var walker = new AmbientWalker(1, 0.0, 0.2, 0.0, 0.7, route, Clips(MechanicClips));
        var visited = new List<int>();
        var last = walker.Target;
        var x0 = walker.X;
        var z0 = walker.Z;
        var maxStep = 0.0;
        for (var t = 0.0; t < 2000.0 && visited.Count < 9; t += 0.05)
        {
            walker.Update(0.05);
            maxStep = System.Math.Max(maxStep, System.Math.Sqrt((walker.X - x0) * (walker.X - x0) + (walker.Z - z0) * (walker.Z - z0)));
            x0 = walker.X;
            z0 = walker.Z;
            if (!walker.Walking && !walker.Turning && walker.Target != last)
            {
                last = walker.Target;
            }
            var at = route[walker.Target];
            if (!walker.Walking && !walker.Turning && System.Math.Abs(walker.X - at.X) < 1e-9 && System.Math.Abs(walker.Z - at.Z) < 1e-9 && (visited.Count == 0 || visited[^1] != walker.Target))
                visited.Add(walker.Target);
        }
        Assert.True(visited.Count >= 9, "the walker must keep going");
        for (var i = 1; i < visited.Count; i++)
            Assert.Equal((visited[i - 1] + 1) % route.Count, visited[i]);
        // No step of a frame is longer than the speed allows.
        Assert.True(maxStep <= 0.7 * 0.05 + 1e-9, $"largest step {maxStep}");
    }

    [Fact]
    public void Walker_StartsByHeadingForTheNearestWaypoint()
    {
        var route = new List<(double X, double Z)> { (50, 0), (3, 4), (-20, 5) };
        var walker = new AmbientWalker(5, 3.1, 4.1, 0.0, 0.7, route, Clips(MechanicClips));
        Assert.Equal(1, walker.Target);
    }

    [Fact]
    public void Walker_WithNoRoute_NeverLeavesItsPlace_AndKeepsChangingActivity()
    {
        var walker = new AmbientWalker(9, 4.0, -2.0, 1.0, 0.0, new List<(double X, double Z)>(), Clips("idle", "idle_a", "idle_b", "idle_c"));
        var versions = new HashSet<int>();
        for (var t = 0.0; t < 300.0; t += 0.1)
        {
            walker.Update(0.1);
            versions.Add(walker.Request.Version);
        }
        Assert.Equal(4.0, walker.X, 9);
        Assert.Equal(-2.0, walker.Z, 9);
        Assert.Equal(1.0, walker.Yaw, 9);
        Assert.False(walker.Walking);
        Assert.True(versions.Count > 5, $"only {versions.Count} activities in 300 s");
    }

    [Fact]
    public void Walker_ASameSeed_IsTheSameWander_AndTwoSeedsDiffer()
    {
        var route = new List<(double X, double Z)> { (6, 0), (6, 6), (0, 6) };
        double Run(int seed)
        {
            var w = new AmbientWalker(seed, 0, 0, 0, 0.7, route, Clips(MechanicClips));
            for (var i = 0; i < 4000; i++)
                w.Update(0.05);
            return w.X * 1000.0 + w.Z + w.Request.Version * 1e6;
        }
        Assert.Equal(Run(3), Run(3), 9);
        Assert.NotEqual(Run(3), Run(4));
    }

    [Fact]
    public void Walker_AJobPlaysItsStartOnce_ThenLoopsTheMiddle_ThenTheEnd()
    {
        var clips = Clips("idle", "right_hit_a_start", "right_hit_a_mid", "right_hit_a_end", "wkC_forward01");
        // Only a job to choose from (no plain idle besides the rest clip): the first dwell can be a job; find a seed whose first activity is it.
        for (var seed = 0; seed < 200; seed++)
        {
            var w = new AmbientWalker(seed, 0, 0, 0, 0.7, new List<(double X, double Z)>(), clips);
            if (w.Request.Clip != "right_hit_a_start")
                continue;
            Assert.False(w.Request.Loop);
            var seen = new List<string> { w.Request.Clip };
            for (var t = 0.0; t < 60.0; t += 0.05)
            {
                w.Update(0.05);
                if (seen[^1] != w.Request.Clip)
                    seen.Add(w.Request.Clip);
            }
            Assert.Equal("right_hit_a_start", seen[0]);
            Assert.Equal("right_hit_a_mid", seen[1]);
            Assert.Equal("right_hit_a_end", seen[2]);
            return;
        }
        Assert.Fail("no seed started with the job");
    }
}
