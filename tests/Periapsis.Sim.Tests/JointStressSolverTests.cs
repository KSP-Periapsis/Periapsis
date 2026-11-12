// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1618: the joint stress sweep on hand-made craft with known answers (no install).</summary>
public class JointStressSolverTests
{
    private static CraftAssemblyPart Part(string id, string? parent, Vec3 at, double kg, string? strutTo = null) =>
        new(id, "p", new Pose(at, Quat.Identity), kg, ParentInstanceId: parent, StrutTargetInstanceId: strutTo);

    private static (StressTopology Topology, StressFrame Frame) Setup(IReadOnlyList<CraftAssemblyPart> parts, double limitForce = 1000.0, double limitMoment = 1000.0)
    {
        var topology = StressTopology.Build(parts, (_, _, _) => (limitForce, limitMoment));
        var frame = new StressFrame();
        frame.Resize(parts.Count);
        var mass = 0.0;
        var com = Vec3.Zero;
        foreach (var p in parts)
        {
            mass += p.MassKg!.Value;
            com += p.LocalPose.Position * p.MassKg!.Value;
        }
        com /= mass;
        for (var i = 0; i < parts.Count; i++)
        {
            frame.Mass[i] = parts[i].MassKg!.Value;
            frame.Position[i] = parts[i].LocalPose.Position - com;
        }
        return (topology, frame);
    }

    private static void Push(StressFrame frame, int i, Vec3 force)
    {
        frame.Force[i] += force;
        frame.Torque[i] += Vec3.Cross(frame.Position[i], force);
    }

    [Fact]
    public void A_lateral_force_on_the_tip_gives_the_shear_and_moment_of_the_beam()
    {
        // Two 100 kg parts 2 m apart; 100 N sideways on the child. The craft accelerates at 0.5 m/s^2, so the child's mass takes 50 N of the push and the joint the other 50 N,
        // at an arm of 1 m (the joint is midway): 50 N shear, 50 N m bending.
        var parts = new[] { Part("root", null, new Vec3(0, 0, 0), 100), Part("tip", "root", new Vec3(0, 2, 0), 100) };
        var (topology, frame) = Setup(parts);
        Push(frame, 1, new Vec3(100, 0, 0));
        var result = new StressResult();
        JointStressSolver.Solve(topology, frame, result);
        var expected = System.Math.Sqrt(0.05 * 0.05 + 0.05 * 0.05);
        Assert.True(System.Math.Abs(result.Ratio[1] - expected) < 1e-12, $"ratio {result.Ratio[1]}");
        Assert.True(System.Math.Abs(result.WorstForce - 50.0) < 1e-9);
        Assert.True(System.Math.Abs(result.WorstMoment - 50.0) < 1e-9);
    }

    [Fact]
    public void A_craft_with_no_external_force_carries_no_load()
    {
        var parts = new[] { Part("a", null, Vec3.Zero, 500), Part("b", "a", new Vec3(0, 1.5, 0), 200), Part("c", "b", new Vec3(1, 1.5, 0), 50) };
        var (topology, frame) = Setup(parts);
        var result = new StressResult();
        JointStressSolver.Solve(topology, frame, result);
        Assert.True(result.WorstRatio < 1e-15);
    }

    [Fact]
    public void A_uniform_push_through_the_centre_loads_only_by_where_the_mass_is()
    {
        // Thrust on the root of a two-part stack pushes the child: compression = the child's share of the thrust.
        var parts = new[] { Part("engine", null, Vec3.Zero, 300), Part("tank", "engine", new Vec3(0, 2, 0), 700) };
        var (topology, frame) = Setup(parts, limitForce: 10_000);
        Push(frame, 0, new Vec3(0, 10_000, 0));
        var result = new StressResult();
        JointStressSolver.Solve(topology, frame, result);
        // 7,000 N of compression; compression is held twice as well; the push is along the joint, so there is no moment about the joint.
        Assert.True(System.Math.Abs(result.Ratio[1] - 7000.0 / (2 * 10_000)) < 1e-12, $"ratio {result.Ratio[1]}");
    }

    [Fact]
    public void A_spinning_craft_pulls_its_tip_outward_with_m_omega_squared_r()
    {
        var parts = new[] { Part("hub", null, Vec3.Zero, 1e9), Part("tip", "hub", new Vec3(0, 4, 0), 10) };
        var (topology, frame) = Setup(parts, limitForce: 1000);
        frame.Omega = new Vec3(0, 0, 2); // 2 rad/s about z; the tip sits 4 m out
        var result = new StressResult();
        JointStressSolver.Solve(topology, frame, result);
        // 10 kg * 4 rad^2/s^2 * 4 m = 160 N of tension along the arm.
        Assert.True(System.Math.Abs(result.WorstForce - 160.0) < 1e-3, $"force {result.WorstForce}");
    }

    [Fact]
    public void A_strut_across_the_joint_halves_its_load()
    {
        var plain = new[] { Part("root", null, Vec3.Zero, 100), Part("tip", "root", new Vec3(0, 2, 0), 100), Part("strut", "root", new Vec3(0.5, 0, 0), 0.0001) };
        var strutted = new[] { Part("root", null, Vec3.Zero, 100), Part("tip", "root", new Vec3(0, 2, 0), 100), Part("strut", "root", new Vec3(0.5, 0, 0), 0.0001, strutTo: "tip") };
        double Ratio(CraftAssemblyPart[] parts)
        {
            var (topology, frame) = Setup(parts);
            Push(frame, 1, new Vec3(100, 0, 0));
            var result = new StressResult();
            JointStressSolver.Solve(topology, frame, result);
            return result.Ratio[1];
        }
        Assert.True(System.Math.Abs(Ratio(strutted) - Ratio(plain) / 2) < 1e-9);
    }

    [Fact]
    public void A_joint_breaks_only_after_three_ticks_over_its_limit()
    {
        var parts = new[] { Part("root", null, Vec3.Zero, 100), Part("tip", "root", new Vec3(0, 2, 0), 100) };
        var (topology, frame) = Setup(parts, limitForce: 10, limitMoment: 10);
        Push(frame, 1, new Vec3(1000, 0, 0));
        var result = new StressResult();
        JointStressSolver.Solve(topology, frame, result);
        Assert.Equal(0, result.BreakCount);
        JointStressSolver.Solve(topology, frame, result);
        Assert.Equal(0, result.BreakCount);
        JointStressSolver.Solve(topology, frame, result);
        Assert.Equal(1, result.BreakCount);
        Assert.Equal(1, result.Breaks[0]);
    }

    [Fact]
    public void A_tick_under_the_limit_starts_the_count_over()
    {
        var parts = new[] { Part("root", null, Vec3.Zero, 100), Part("tip", "root", new Vec3(0, 2, 0), 100) };
        var (topology, frame) = Setup(parts, limitForce: 10, limitMoment: 10);
        var result = new StressResult();
        Push(frame, 1, new Vec3(1000, 0, 0));
        JointStressSolver.Solve(topology, frame, result);
        JointStressSolver.Solve(topology, frame, result);
        frame.Strength = 1000; // a tick well under the limit
        JointStressSolver.Solve(topology, frame, result);
        frame.Strength = 1;
        JointStressSolver.Solve(topology, frame, result);
        JointStressSolver.Solve(topology, frame, result);
        Assert.Equal(0, result.BreakCount);
    }

    [Fact]
    public void The_threaded_and_inline_runs_are_the_same_to_the_bit()
    {
        var rng = new System.Random(1618);
        var parts = new List<CraftAssemblyPart> { Part("p0", null, Vec3.Zero, 500) };
        for (var i = 1; i < 601; i++)
            parts.Add(Part("p" + i, "p" + rng.Next(i), new Vec3(rng.NextDouble() * 10, rng.NextDouble() * 30, rng.NextDouble() * 10), 10 + rng.NextDouble() * 900));
        var (topology, frame) = Setup(parts, 1e5, 1e5);
        for (var i = 0; i < parts.Count; i++)
            Push(frame, i, new Vec3(rng.NextDouble() - 0.5, rng.NextDouble(), rng.NextDouble() - 0.5) * 2000);
        frame.Omega = new Vec3(0.1, 0.2, -0.05);
        frame.Alpha = new Vec3(0.3, -0.1, 0.2);
        var inline = new StressResult();
        var threaded = new StressResult();
        new TickWorker(() => JointStressSolver.Solve(topology, frame, inline), threaded: false).Start();
        var worker = new TickWorker(() => JointStressSolver.Solve(topology, frame, threaded), threaded: true);
        worker.Start();
        worker.Join();
        for (var i = 0; i < parts.Count; i++)
            Assert.Equal(System.BitConverter.DoubleToInt64Bits(inline.Ratio[i]), System.BitConverter.DoubleToInt64Bits(threaded.Ratio[i]));
    }

    [Fact]
    public void The_sweep_allocates_nothing()
    {
        var parts = new List<CraftAssemblyPart> { Part("p0", null, Vec3.Zero, 500) };
        for (var i = 1; i < 601; i++)
            parts.Add(Part("p" + i, "p" + (i - 1), new Vec3(0, i, 0), 100));
        var (topology, frame) = Setup(parts, 1e5, 1e5);
        Push(frame, 600, new Vec3(10, 0, 0));
        var result = new StressResult();
        var worker = new TickWorker(() => JointStressSolver.Solve(topology, frame, result), threaded: false);
        worker.Start();
        worker.Join();
        var before = System.GC.GetAllocatedBytesForCurrentThread();
        for (var k = 0; k < 100; k++)
        {
            worker.Start();
            worker.Join();
        }
        Assert.Equal(before, System.GC.GetAllocatedBytesForCurrentThread());
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (var k = 0; k < 1000; k++)
            JointStressSolver.Solve(topology, frame, result);
        _out.WriteLine($"sweep of 601 parts: {watch.Elapsed.TotalMilliseconds:F1} us mean (1,000 runs)");
    }

    private readonly Xunit.Abstractions.ITestOutputHelper _out;
    public JointStressSolverTests(Xunit.Abstractions.ITestOutputHelper output) => _out = output;

    [Fact]
    public void The_bend_is_zero_in_normal_flight_and_a_few_degrees_at_the_limit()
    {
        Assert.Equal(0.0, Periapsis.Sim.Presentation.DemoFreePlaySession.BendAngle(0.5));
        Assert.Equal(0.0, Periapsis.Sim.Presentation.DemoFreePlaySession.BendAngle(0.65));
        Assert.True(Periapsis.Sim.Presentation.DemoFreePlaySession.BendAngle(0.8) > 0);
        var atLimit = Periapsis.Sim.Presentation.DemoFreePlaySession.BendAngle(1.0) * 180 / System.Math.PI;
        Assert.True(atLimit > 1 && atLimit <= 3, $"{atLimit} deg");
        Assert.Equal(Periapsis.Sim.Presentation.DemoFreePlaySession.BendAngle(1.0), Periapsis.Sim.Presentation.DemoFreePlaySession.BendAngle(2.0));
    }
}
