// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Geometry;
using Periapsis.Data.Parts;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Thermal;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 070 Verification → Unit: <see cref="PartThermalModel"/> and the per-part exposure it is fed.</summary>
public class PartThermalModelTests
{
    private static PartThermalInput Part(string id = "p", double capacity = 1e5, double limit = 2000, double emissivity = 0.8,
        double exposed = 1.0, double total = 6.0, double heat = 0) =>
        new(id, capacity, limit, emissivity, exposed, total, heat);

    [Fact]
    public void ConstantFlow_NeverExceedsTheRecoveryTemperature_AtAnyStepSize()
    {
        var flow = new ThermalFlow(250, 3000, 500);
        foreach (var dt in new[] { 0.02, 0.05, 0.5, 5.0 })
        {
            var t = new[] { 300.0 };
            var peak = 0.0;
            // 2000 s: ten time constants (C / hA = 1e5 / 500 = 200 s).
            for (var i = 0; i < (int)System.Math.Round(2000 / dt); i++)
            {
                t = PartThermalModel.Step(new[] { Part(emissivity: 0) }, t, null, flow, dt).Temperatures;
                peak = System.Math.Max(peak, t[0]);
            }
            Assert.True(peak <= 3000 + 1e-9, $"dt {dt}: peak {peak}");
            Assert.True(peak > 2900, $"dt {dt}: never approached the recovery temperature ({peak})");
        }
    }

    [Fact]
    public void Vacuum_CoolsMonotonically_AtTheStefanBoltzmannRate()
    {
        const double c = 1e5, eps = 0.8, area = 4.0, t0 = 2000, ambient = 280, dt = 0.01;
        var part = Part(capacity: c, emissivity: eps, exposed: 0, total: area);
        var t = new[] { t0 };
        var next = PartThermalModel.Step(new[] { part }, t, null, ThermalFlow.Vacuum(ambient), dt).Temperatures;

        // Independent physics: dT/dt = -eps sigma A (T^4 - Ta^4) / C, computed by hand from the inputs.
        var expectedRate = eps * 5.670374419e-8 * area * (System.Math.Pow(t0, 4) - System.Math.Pow(ambient, 4)) / c;
        var measuredRate = (t0 - next[0]) / dt;
        Assert.InRange(measuredRate, expectedRate * 0.99, expectedRate * 1.01);

        var previous = next[0];
        for (var i = 0; i < 5000; i++)
        {
            next = PartThermalModel.Step(new[] { part }, next, null, ThermalFlow.Vacuum(ambient), 1.0).Temperatures;
            Assert.True(next[0] <= previous && next[0] >= ambient, $"step {i}: {previous} -> {next[0]}");
            previous = next[0];
        }
    }

    [Fact]
    public void Conduction_ConservesHeat()
    {
        var parts = new[] { Part("a", capacity: 2e5, emissivity: 0), Part("b", capacity: 5e4, emissivity: 0), Part("c", capacity: 1e5, emissivity: 0) };
        var t = new[] { 1500.0, 300.0, 800.0 };
        var links = new[] { new ThermalLink(0, 1, 400), new ThermalLink(1, 2, 250), new ThermalLink(0, 2, 100) };
        var before = parts.Select((p, i) => p.HeatCapacity * t[i]).Sum();
        var after = t;
        for (var i = 0; i < 4000; i++)
            after = PartThermalModel.Step(parts, after, links, ThermalFlow.Vacuum(280), 0.5).Temperatures;
        var sum = parts.Select((p, i) => p.HeatCapacity * after[i]).Sum();
        Assert.InRange(sum - before, -1e-6 * before, 1e-6 * before);
        Assert.InRange(after[0] - after[1], -1, 1); // and it did equalise
    }

    [Fact]
    public void EngineHeat_ZeroAtZeroThrottle_ProportionalToThrottle()
    {
        Assert.Equal(0, PartThermalModel.EngineHeat(200, 0));
        Assert.Equal(PartThermalModel.EngineHeat(200, 1) / 2, PartThermalModel.EngineHeat(200, 0.5), 9);
        var hot = PartThermalModel.Step(new[] { Part(emissivity: 0, heat: PartThermalModel.EngineHeat(200, 1)) },
            new[] { 300.0 }, null, ThermalFlow.Vacuum(280), 10).Temperatures[0];
        var expected = 300 + PartThermalModel.EngineHeat(200, 1) * 10 / 1e5;
        Assert.Equal(expected, hot, 6);
    }

    [Fact]
    public void Overheat_ReportsAboveTheLimit_NotAtIt()
    {
        var parts = new[] { Part("at", limit: 1000, emissivity: 0), Part("over", limit: 999.9, emissivity: 0) };
        var (_, over) = PartThermalModel.Step(parts, new[] { 1000.0, 1000.0 }, null, ThermalFlow.Vacuum(1000), 0);
        Assert.Equal(new[] { 1 }, over);
    }

    [Fact]
    public void StepSize_HeatingRunsAgree()
    {
        double Run(double dt)
        {
            var t = new[] { 300.0 };
            var flow = new ThermalFlow(250, 4000, 300);
            for (var i = 0; i < (int)System.Math.Round(10 / dt); i++)
                t = PartThermalModel.Step(new[] { Part(capacity: 3e4) }, t, null, flow, dt).Temperatures;
            return t[0];
        }
        var fine = Run(0.02);
        var coarse = Run(0.08);
        Assert.True(fine > 500, $"barely heated: {fine}");
        Assert.InRange(coarse - fine, -1.0, 1.0);
    }

    [Fact]
    public void RecoveryTemperature_IsStagnationBelowTheBand_ShockAboveIt()
    {
        var low = PartThermalModel.RecoveryTemperature(250, 300, 1.0, 21, 0.75);
        Assert.Equal(250 * 1.2, low, 9);
        var high = PartThermalModel.RecoveryTemperature(250, 2300, 7.0, 21, 0.75);
        Assert.Equal(System.Math.Max(250 * (1 + 0.2 * 49), 21 * System.Math.Pow(2300, 0.75)), high, 6);
    }

    [Fact]
    public void Rails_RelaxesTowardAmbient_AndHoldsBelowTheLimit()
    {
        Assert.True(PartThermalModel.RelaxOnRails(1500, 280, 100, 0.003, 2000) < 1500);
        Assert.True(PartThermalModel.RelaxOnRails(2500, 280, 0, 0.003, 2000) < 2000);
    }

    // ── shielding: exposure from the drag cubes, the same data drag uses ─────────────────────

    /// <summary>
    /// A two-part stack along the part +Y axis, which plan 048 established is the stack axis (body +Z,
    /// the nose, maps to part +Y). The faces the two parts share are occluded. Flying nose-first the
    /// front part's +Y face meets the flow and the rear part's is covered; reversing the flow swaps
    /// them. The direction is fixed by the 048 convention, independent of the thermal code.
    /// </summary>
    [Fact]
    public void Shielding_LeadingPartIsExposed_ReversingTheFlowSwapsThem()
    {
        var faces = Enumerable.Range(0, 6).Select(_ => new DragCubeFace(1.0, 0.8, 0.5)).ToArray();
        var cubes = new Dictionary<string, PartDragCubes>
        {
            ["box"] = new("Test/box", new[] { new DragCube("Default", faces, new Vec3d(0, 0, 0), new Vec3d(1, 1, 1)) }),
        };
        var parts = new[]
        {
            new CraftAssemblyPart("front", "box", new Pose(new Vec3(0, 0, 1), Quat.Identity), 1.0),
            new CraftAssemblyPart("rear", "box", new Pose(new Vec3(0, 0, -1), Quat.Identity), 1.0),
        };
        var occlusion = new VesselDragOcclusion(
            new Dictionary<string, double[]>
            {
                ["front"] = new double[] { 0, 0, 0, 1, 0, 0 }, // -Y covered by the rear part
                ["rear"] = new double[] { 0, 0, 1, 0, 0, 0 },  // +Y covered by the front part
            },
            new Dictionary<string, string>());

        var forward = VesselAeroSampler.SampleExposure(Quat.Identity, new Vec3(0, 0, 100), parts, cubes, dragOcclusion: occlusion);
        Assert.Equal(1.0, forward["front"].ExposedArea, 9);
        Assert.Equal(0.0, forward["rear"].ExposedArea, 9);
        Assert.Equal(6.0, forward["rear"].TotalArea, 9);

        var reversed = VesselAeroSampler.SampleExposure(Quat.Identity, new Vec3(0, 0, -100), parts, cubes, dragOcclusion: occlusion);
        Assert.Equal(0.0, reversed["front"].ExposedArea, 9);
        Assert.Equal(1.0, reversed["rear"].ExposedArea, 9);

        // And in the model the exposed part heats faster.
        var flow = new ThermalFlow(250, 3000, 200);
        var inputs = new[]
        {
            Part("front", exposed: forward["front"].ExposedArea, total: 6),
            Part("rear", exposed: forward["rear"].ExposedArea, total: 6),
        };
        var t = PartThermalModel.Step(inputs, new[] { 300.0, 300.0 }, null, flow, 5).Temperatures;
        Assert.True(t[0] > t[1] + 10, $"front {t[0]} rear {t[1]}");
    }

    /// <summary>
    /// Plan 070 Editor finding: a pod + heat shield placed shield-first diverged to sideways within
    /// 8 s, because drag acted at each part's origin and the shield's origin is ahead of the centre
    /// of mass. The shield declares <c>CoPOffset = 0, 1, 0</c> (toward the pod). With drag applied
    /// there, a small tilt off shield-first must produce a torque that turns the nose back toward
    /// retrograde; without it, away. The restoring direction is plain mechanics, not the sampler's.
    /// </summary>
    [Fact]
    public void ShieldFirst_CentreOfPressureOffset_MakesTheDragTorqueRestoring()
    {
        var faces = Enumerable.Range(0, 6).Select(_ => new DragCubeFace(1.0, 0.8, 0.5)).ToArray();
        var cubes = new Dictionary<string, PartDragCubes>
        {
            ["shield"] = new("Test/shield", new[] { new DragCube("Default", faces, new Vec3d(0, 0, 0), new Vec3d(1, 1, 1)) }),
        };
        // Body frame, CoM at the origin, nose +Z: the shield 0.5 m behind the CoM.
        var parts = new[] { new CraftAssemblyPart("shield", "shield", new Pose(new Vec3(0, 0, -0.5), Quat.Identity), 100.0) };
        var alpha = 5 * System.Math.PI / 180;
        // Moving tail (shield) first, tilted 5 degrees about X.
        var velocity = new Vec3(0, System.Math.Sin(alpha), -System.Math.Cos(alpha)) * 300;
        var noOffset = new VesselDragOcclusion(new Dictionary<string, double[]>(), new Dictionary<string, string>());
        var withOffset = noOffset with { CentreOfPressureOffsets = new Dictionary<string, Vec3> { ["shield"] = new Vec3(0, 1, 0) } };

        var plain = VesselAeroSampler.Sample(Quat.Identity, velocity, 3, 0.05, parts, cubes, DragCubeSamplerTests.Fixture(), dragOcclusion: noOffset);
        var offset = VesselAeroSampler.Sample(Quat.Identity, velocity, 3, 0.05, parts, cubes, DragCubeSamplerTests.Fixture(), dragOcclusion: withOffset);

        // Restoring = rotating the nose (+Z) toward -velocity's (−Y) side = positive about X.
        Assert.True(plain.NetTorque.X < 0, $"without the offset the torque should diverge: {plain.NetTorque}");
        Assert.True(offset.NetTorque.X > 0, $"with the offset the torque should restore: {offset.NetTorque}");
        Assert.Equal(plain.NetForce.Magnitude, offset.NetForce.Magnitude, 9);
    }
}
