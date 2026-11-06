// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1504: the vessel's render parts are given again when every per-frame input is equal by value, and rebuilt when one differs.</summary>
public class RenderPartsMemoTests
{
    private static CraftAssemblyPart[] Parts() => new[]
    {
        new CraftAssemblyPart("pod", "pod", new Pose(Vec3.Zero, Quat.Identity), 1.0),
        new CraftAssemblyPart("wheel", "wheel", new Pose(new Vec3(0, -1, 0), Quat.Identity), 1.0, ParentInstanceId: "pod"),
        new CraftAssemblyPart("eng", "eng", new Pose(new Vec3(0, -2, 0), Quat.Identity), 1.0, Stage: 0, ParentInstanceId: "pod"),
    };

    private static IReadOnlyList<RenderPartSnapshot> Snapshot(
        CraftAssemblyPart[] parts,
        Dictionary<string, WheelState>? wheels = null,
        HashSet<string>? burning = null,
        Dictionary<string, double>? deflections = null,
        Quat? controlFrame = null) =>
        SimPresentationAdapter.BuildVesselSnapshot(
            0, "v", assemblyParts: parts, wheelStatesByInstanceId: wheels, activatedPartIds: burning,
            controlSurfaceDeflectionsByInstanceId: deflections, controlFrame: controlFrame).Parts!;

    private static void AssertSame(IReadOnlyList<RenderPartSnapshot> a, IReadOnlyList<RenderPartSnapshot> b)
    {
        Assert.Equal(a.Count, b.Count);
        for (var i = 0; i < a.Count; i++)
        {
            Assert.Equal(a[i].PartInstanceId, b[i].PartInstanceId);
            Assert.True(a[i].VesselBodyLocalPosition.Equals(b[i].VesselBodyLocalPosition));
            Assert.Equal(BitConverter.DoubleToInt64Bits(a[i].WheelSteeringAngleRadians), BitConverter.DoubleToInt64Bits(b[i].WheelSteeringAngleRadians));
            Assert.Equal(BitConverter.DoubleToInt64Bits(a[i].ControlSurfaceDeflectionRadians), BitConverter.DoubleToInt64Bits(b[i].ControlSurfaceDeflectionRadians));
            Assert.Equal(a[i].EngineRunning, b[i].EngineRunning);
        }
    }

    [Fact]
    public void Equal_inputs_in_new_collections_give_the_kept_list_and_it_is_the_fresh_one()
    {
        var parts = Parts();
        var first = Snapshot(parts, new Dictionary<string, WheelState> { ["wheel"] = new WheelState(0.1, 0.2, 0.3) }, new HashSet<string> { "eng" });
        var second = Snapshot(parts, new Dictionary<string, WheelState> { ["wheel"] = new WheelState(0.1, 0.2, 0.3) }, new HashSet<string> { "eng" });
        Assert.Same(first, second);
        // The same content built from another list is built fresh.
        AssertSame(Snapshot(parts.ToArray(), new Dictionary<string, WheelState> { ["wheel"] = new WheelState(0.1, 0.2, 0.3) }, new HashSet<string> { "eng" }), second);
    }

    [Fact]
    public void An_absent_map_and_an_empty_one_are_the_same_input()
    {
        var parts = Parts();
        var first = Snapshot(parts);
        var second = Snapshot(parts, new Dictionary<string, WheelState>(), new HashSet<string>(), new Dictionary<string, double>());
        Assert.Same(first, second);
    }

    [Fact]
    public void A_changed_input_gives_a_new_list_with_the_new_values()
    {
        var parts = Parts();
        var burning = new HashSet<string> { "eng" };
        var first = Snapshot(parts, null, burning);
        Assert.True(first.Single(p => p.PartInstanceId == "eng").EngineRunning);

        burning.Clear();
        var second = Snapshot(parts, null, burning);
        Assert.NotSame(first, second);
        Assert.False(second.Single(p => p.PartInstanceId == "eng").EngineRunning);

        var deflections = new Dictionary<string, double> { ["wheel"] = 0.25 };
        var third = Snapshot(parts, null, burning, deflections);
        Assert.NotSame(second, third);
        Assert.Equal(0.25, third.Single(p => p.PartInstanceId == "wheel").ControlSurfaceDeflectionRadians);
        deflections["wheel"] = 0.5;
        var fourth = Snapshot(parts, null, burning, deflections);
        Assert.Equal(0.5, fourth.Single(p => p.PartInstanceId == "wheel").ControlSurfaceDeflectionRadians);
        AssertSame(Snapshot(parts.ToArray(), null, burning, deflections), fourth);

        var turned = Snapshot(parts, null, burning, deflections, Quat.FromAxisAngle(Vec3.UnitY, 0.3));
        Assert.NotSame(fourth, turned);
    }

    [Fact]
    public void Another_part_list_is_built_on_its_own()
    {
        var first = Snapshot(Parts());
        var second = Snapshot(Parts());
        Assert.NotSame(first, second);
        AssertSame(first, second);
    }
}
