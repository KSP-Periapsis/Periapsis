// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Scene;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1510 (owner, VAB recipe): a root tank, two radial decouplers with 2x symmetry, a tank on each, then a thermometer pair placed with 2x on the near side tank. The copy on the far tank
/// must stand where the original does on its own tank, carried by the pair's symmetry: for Mirror in the VAB that is the opposite side of the vessel (the front of one tank, the back of the other),
/// not the same side. Radial 2x stays the plane reflection (plan 638), and a pair placed on the flipped twin tank gets the same.
/// </summary>
public class NestedMirror1510Tests
{
    private static PartDefinition Part(string name, string nodes, string rules = "1,1,1,1,0") =>
        PartDefinition.Parse($"PART\n{{\n name = {name}\n rescaleFactor = 1\n{nodes}\n attachRules = {rules}\n}}\n");

    private static readonly PartDefinition Tank = Part("tankN", " node_stack_top = 0,1,0,0,1,0,1\n node_stack_bottom = 0,-1,0,0,-1,0,1\n node_attach = 0.625,0,0,1,0,0,1");
    private static readonly PartDefinition Sensor = Part("sensorN", " node_attach = 0,0,0,1,0,0", "0,1,0,1,1");

    private static Func<string, PartDefinition?> Lookup => n => n == "tankN" ? Tank : n == "sensorN" ? Sensor : null;

    private static Vec3 Reflect(Vec3 p, Vec3 mid, Vec3 n) => p - n * (2.0 * Vec3.Dot(p - mid, n));

    private static Vec3 Negate(Vec3 p, int axis) => axis switch
    {
        0 => new Vec3(-p.X, p.Y, p.Z),
        1 => new Vec3(p.X, -p.Y, p.Z),
        2 => new Vec3(p.X, p.Y, -p.Z),
        _ => p,
    };

    private static readonly Vec3[] Probes = { new(0.3, -0.8, 0.07), new(-0.5, 0.2, 0.4), new(0.9, 0.1, -0.6), new(0.0, 0.0, 0.25) };

    /// <summary>Root, a pair of tanks with the given method (the second one is the twin), and the sensor pair on the chosen tank (0 primary, 1 twin) at its front (+Z) face.</summary>
    private static (EditorAssemblyDraft Draft, EditorAssemblyDraftEntry TankA, EditorAssemblyDraftEntry TankB, EditorAssemblyDraftEntry SensorA, EditorAssemblyDraftEntry SensorB) Build(EditorSymmetryMethod method, int placedOn)
    {
        var draft = new EditorAssemblyDraft(EditorFacility.VAB);
        var rootId = draft.PlaceRoot("tankN");
        draft.ToolMethod = method;
        draft.RadialCount = 2;
        var surface = Tank.GetAttachmentNodes().First(n => n.Key == "node_attach");
        var sensorSurface = Sensor.GetAttachmentNodes().First(n => n.Key == "node_attach");
        var tanks = EditorPlacement.Commit(draft, Lookup, new EditorInHand(Tank), new EditorCandidate(rootId, surface, surface, Surface: true), new Pose(new Vec3(1.2, 0.3, 0), Quat.Identity), null, Vec3.UnitY);
        Assert.Equal(2, tanks.LandedRoots.Count);
        draft.TryGetEntry(tanks.LandedRoots[0], out var a);
        draft.TryGetEntry(tanks.LandedRoots[1], out var b);
        var host = placedOn == 0 ? a : b;
        var onFront = new Pose(host.AssemblyPose.Position + new Vec3(0, 0.1, 0.6), Quat.FromAxisAngle(Vec3.UnitX, System.Math.PI / 2));
        var sensors = EditorPlacement.Commit(draft, Lookup, new EditorInHand(Sensor), new EditorCandidate(host.EntryId, surface, sensorSurface, Surface: true), onFront, null, Vec3.UnitY);
        Assert.Equal(2, sensors.LandedRoots.Count);
        draft.TryGetEntry(sensors.LandedRoots[0], out var sa);
        draft.TryGetEntry(sensors.LandedRoots[1], out var sb);
        return (draft, a, b, sa, sb);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Mirror_2x_pair_on_a_tank_of_a_mirror_pair_goes_one_on_each_tank_on_opposite_sides(int placedOn)
    {
        var (_, tankA, tankB, s1, s2) = Build(EditorSymmetryMethod.Mirror, placedOn);
        // One on each tank.
        Assert.Equal(new[] { tankA.EntryId, tankB.EntryId }.OrderBy(x => x), new[] { s1.ParentEntryId!, s2.ParentEntryId! }.OrderBy(x => x));
        var onA = s1.ParentEntryId == tankA.EntryId ? s1 : s2;
        var onB = onA == s1 ? s2 : s1;
        // The offset from its tank: one on the front (+Z) face of its tank, the other on the back (-Z) face: the point reflection about the vessel axis.
        var offA = onA.AssemblyPose.Position - tankA.AssemblyPose.Position;
        var offB = onB.AssemblyPose.Position - tankB.AssemblyPose.Position;
        Assert.True(System.Math.Abs(offA.Z + offB.Z) < 1e-9 && System.Math.Abs(offA.Z) > 0.3, $"offsets {offA} {offB}");
        Assert.True(System.Math.Abs(offA.X + offB.X) < 1e-9, $"offsets {offA} {offB}");
        Assert.True(System.Math.Abs(offA.Y - offB.Y) < 1e-9);
        // Strict: the pair is the point reflection about the vessel axis (the tanks' midpoint line): positions mirrored through the axis, heights equal.
        var mid = (tankA.AssemblyPose.Position + tankB.AssemblyPose.Position) * 0.5;
        var want = new Vec3(2 * mid.X - onA.AssemblyPose.Position.X, onA.AssemblyPose.Position.Y, 2 * mid.Z - onA.AssemblyPose.Position.Z);
        Assert.True((want - onB.AssemblyPose.Position).Magnitude < 1e-9, $"want {want} got {onB.AssemblyPose.Position}");
        // The twin's outward direction (its own X, the mount axis) points away from the axis, as the primary's does from its tank's side: reflected across the plane normal to the aim.
        var aim = new Vec3(onA.AssemblyPose.Position.X - mid.X, 0, onA.AssemblyPose.Position.Z - mid.Z).Normalized;
        // A Mirror twin is a turned copy (plan 560/353), so only what the reflection fixes is exact: the mount axis (own X) and the hangar vertical.
        foreach (var p in new[] { new Vec3(0.9, 0, 0), new Vec3(0.2, 0, 0), new Vec3(0.5, 0, 0) })
        {
            var pa = onA.AssemblyPose.Position + onA.AssemblyPose.Rotation.Rotate(p);
            var pb = onB.AssemblyPose.Position + onB.AssemblyPose.Rotation.Rotate(p);
            var r = Reflect(pa, mid, aim); // the plane with normal = aim through the axis point (the one OppositeTwin uses)
            Assert.True((r - pb).Magnitude < 1e-9, $"mount probe {p.X}: {(r - pb).Magnitude:E2} m from the reflection");
        }
        Assert.Equal(0, onB.MirrorAxis < 0 ? 0 : 1);
    }

    [Fact]
    public void Mirror_rule_holds_three_deep_a_pair_on_a_pair_on_a_pair()
    {
        var (draft, tankA, tankB, s1, s2) = Build(EditorSymmetryMethod.Mirror, 0);
        var surface = Tank.GetAttachmentNodes().First(n => n.Key == "node_attach");
        var sensorSurface = Sensor.GetAttachmentNodes().First(n => n.Key == "node_attach");
        var mid = (tankA.AssemblyPose.Position + tankB.AssemblyPose.Position) * 0.5;
        // Third level: a tank-shaped part on the sensor that sits on tank A's front (offset sideways and up on the sensor).
        var level2 = s1.ParentEntryId == tankA.EntryId ? s1 : s2;
        var other2 = level2 == s1 ? s2 : s1;
        var at = new Pose(level2.AssemblyPose.Position + new Vec3(0.3, 0.2, 0.25), Quat.Identity);
        var third = EditorPlacement.Commit(draft, Lookup, new EditorInHand(Tank), new EditorCandidate(level2.EntryId, sensorSurface, surface, Surface: true), at, null, Vec3.UnitY);
        Assert.Equal(2, third.LandedRoots.Count);
        draft.TryGetEntry(third.LandedRoots[0], out var c1);
        draft.TryGetEntry(third.LandedRoots[1], out var c2);
        var onLevel2 = c1.ParentEntryId == level2.EntryId ? c1 : c2;
        var onOther = onLevel2 == c1 ? c2 : c1;
        Assert.Equal(other2.EntryId, onOther.ParentEntryId);
        var want = new Vec3(2 * mid.X - onLevel2.AssemblyPose.Position.X, onLevel2.AssemblyPose.Position.Y, 2 * mid.Z - onLevel2.AssemblyPose.Position.Z);
        Assert.True((want - onOther.AssemblyPose.Position).Magnitude < 1e-9, $"want {want} got {onOther.AssemblyPose.Position}");
        // And it is the same side-swap relative to its own parent as one level up: the offsets from the parents are point-reflected.
        var offA = onLevel2.AssemblyPose.Position - level2.AssemblyPose.Position;
        var offB = onOther.AssemblyPose.Position - other2.AssemblyPose.Position;
        Assert.True(System.Math.Abs(offA.X + offB.X) < 1e-9 && System.Math.Abs(offA.Z + offB.Z) < 1e-9 && System.Math.Abs(offA.Y - offB.Y) < 1e-9, $"{offA} {offB}");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Radial_2x_pair_on_a_tank_of_a_radial_pair_is_the_plane_reflection_with_the_flip(int placedOn)
    {
        var (_, tankA, tankB, s1, s2) = Build(EditorSymmetryMethod.Radial, placedOn);
        Assert.InRange(tankB.MirrorAxis, 0, 2);
        // s1 is the placed one (the primary), s2 its copy on the other tank.
        var onA = s1;
        var onB = s2;
        Assert.Equal(placedOn == 0 ? tankB.EntryId : tankA.EntryId, onB.ParentEntryId);
        Assert.InRange(onB.MirrorAxis, 0, 2);
        var plane = (tankB.AssemblyPose.Position - tankA.AssemblyPose.Position).Normalized;
        var mid = (tankA.AssemblyPose.Position + tankB.AssemblyPose.Position) * 0.5;
        foreach (var p in Probes)
        {
            var want = Reflect(onA.AssemblyPose.Position + onA.AssemblyPose.Rotation.Rotate(p), mid, plane);
            var got = onB.AssemblyPose.Position + onB.AssemblyPose.Rotation.Rotate(Negate(p, onB.MirrorAxis));
            Assert.True((want - got).Magnitude < 1e-9, $"probe {p.X},{p.Y},{p.Z} is {(want - got).Magnitude:E2} m from the reflection");
        }
    }
}
