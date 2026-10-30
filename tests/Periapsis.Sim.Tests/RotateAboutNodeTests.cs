// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 769: a part turns about the node it is attached by, held (stack ghost) and placed (ring gizmo), twins included, for a node well off the part's centre.</summary>
public class RotateAboutNodeTests
{
    private static PartDefinition Part(string name, string nodes) =>
        PartDefinition.Parse($"PART\n{{\n name = {name}\n rescaleFactor = 1\n{nodes}\n attachRules = 1,1,1,1,0\n}}\n");

    private static readonly PartDefinition Pod = Part("podA", " node_stack_bottom = 0,-0.5,0,0,-1,0,1\n node_attach = 0.4,0,0,1,0,0");
    // A cabin-like part: its stack node is a metre off its origin, along its length.
    private static readonly PartDefinition Cabin = Part("cabinA", " node_stack_top = 0,1.2,0,0,1,0,1\n node_stack_bottom = 0,-1.2,0,0,-1,0,1\n node_attach = 0.6,0,0,1,0,0,1");

    private static AttachmentNode Node(PartDefinition part, string key) => part.GetAttachmentNodes().First(n => n.Key == key);

    private static void Near(Vec3 expected, Vec3 actual, double eps = 1e-9) =>
        Assert.True((expected - actual).Magnitude < eps, $"expected {expected}, got {actual}");

    [Fact]
    public void The_pivot_of_a_stack_attached_part_is_its_off_centre_node_not_its_centre()
    {
        var draft = new EditorAssemblyDraft();
        var pod = draft.PlaceRoot("podA");
        var cabin = draft.Attach(pod, Node(Pod, "node_stack_bottom"), "cabinA", Node(Cabin, "node_stack_top"));
        draft.TryGetEntry(cabin, out var entry);
        var node = EditorGizmoRules.ChildNodeLocal(entry, Cabin);
        Near(new Vec3(0, 1.2, 0), node!.Value);
        var before = entry.AssemblyPose.TransformPoint(node.Value);
        var drag = EditorGizmoDrag.Begin(draft, cabin, true, 2, new Vec3(1, before.Y, -5), Vec3.UnitZ, Vec3.UnitZ, Vec3.UnitX, node)!;
        var a = 60.0 * System.Math.PI / 180.0;
        Assert.True(drag.Update(new Vec3(System.Math.Cos(a), before.Y + System.Math.Sin(a), -5), Vec3.UnitZ, Vec3.UnitZ, Vec3.UnitX, snapRotation: true));
        draft.TryGetEntry(cabin, out var after);
        Near(before, after.AssemblyPose.TransformPoint(node.Value));
        Assert.True((after.AssemblyPose.Position - entry.AssemblyPose.Position).Magnitude > 0.5, "the part's origin swung about the node");
    }

    [Fact]
    public void A_twin_turns_about_its_own_node_too()
    {
        var draft = new EditorAssemblyDraft();
        var pod = draft.PlaceRoot("podA");
        var a = draft.AttachAt(pod, Node(Pod, "node_attach"), "cabinA", Node(Cabin, "node_stack_top"), new Pose(new Vec3(0.5, 0, 0), Quat.Identity));
        var b = draft.AttachAt(pod, Node(Pod, "node_attach"), "cabinA", Node(Cabin, "node_stack_top"), new Pose(new Vec3(-0.5, 0, 0), Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI)));
        draft.FormGroup(new[] { a, b });
        draft.TryGetEntry(a, out var ea);
        draft.TryGetEntry(b, out var eb);
        var node = EditorGizmoRules.ChildNodeLocal(ea, Cabin)!.Value;
        var beforeA = ea.AssemblyPose.TransformPoint(node);
        var beforeB = eb.AssemblyPose.TransformPoint(node);
        var drag = EditorGizmoDrag.Begin(draft, a, true, 2, beforeA + new Vec3(1, 0, -5), Vec3.UnitZ, Vec3.UnitZ, Vec3.UnitX, node)!;
        var t = 90.0 * System.Math.PI / 180.0;
        Assert.True(drag.Update(beforeA + new Vec3(System.Math.Cos(t) * 0 + 0, 1, -5), Vec3.UnitZ, Vec3.UnitZ, Vec3.UnitX, snapRotation: true));
        draft.TryGetEntry(a, out ea);
        draft.TryGetEntry(b, out eb);
        Near(beforeA, ea.AssemblyPose.TransformPoint(node));
        Near(beforeB, eb.AssemblyPose.TransformPoint(node));
    }

    [Fact]
    public void A_held_part_keeps_its_node_on_the_parent_node_through_every_turn()
    {
        var parentPose = new Pose(Vec3.Zero, Quat.Identity);
        var parentNode = Node(Pod, "node_stack_bottom");
        var childNode = Node(Cabin, "node_stack_top");
        var target = parentPose.TransformPoint(EditorPlacement.Position(parentNode));
        foreach (var turn in new[] { 0.0, 37.0, 90.0, 180.0, 251.0 })
        {
            var current = Quat.FromAxisAngle(new Vec3(0.3, 1, 0.2).Normalized, turn * System.Math.PI / 180.0);
            var pose = EditorPlacement.StackGhostPose(parentPose, parentNode, childNode, current);
            Near(target, pose.TransformPoint(EditorPlacement.Position(childNode)));
        }
    }
}
