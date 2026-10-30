// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 754 (owner, 2026-10-29): a node hidden behind another part is not offered to the stack snap; the head's ray test is passed in as a function.</summary>
public class NodeVisibility754Tests
{
    private static PartDefinition Part(string name, string nodes, string rules = "1,1,1,1,0") =>
        PartDefinition.Parse($"PART\n{{\n name = {name}\n rescaleFactor = 1\n{nodes}\n attachRules = {rules}\n}}\n");

    [Fact]
    public void A_hidden_node_is_not_snapped_to_and_the_next_visible_one_is()
    {
        var tank = Part("tankB", " node_stack_top = 0,1,0,0,1,0,1\n node_stack_bottom = 0,-1,0,0,-1,0,1");
        var engine = Part("engineB", " node_stack_top = 0,0.5,0,0,1,0,1", "1,0,1,1,0");
        var draft = new EditorAssemblyDraft();
        var tankId = draft.PlaceRoot("tankB");
        Pose? PoseOf(string id) => draft.TryGetEntry(id, out var e) ? e.AssemblyPose : null;
        Func<string, PartDefinition?> lookup = n => new[] { tank, engine }.FirstOrDefault(p => p.Name == n);
        (double, double)? Project(Vec3 p) => (p.X * 100, p.Y * 100);
        // The engine's top node over the tank's bottom node on screen.
        var ghost = new Vec3(0, -1.5, 0);

        var seen = EditorPlacement.FindStackCandidate(draft, lookup, PoseOf, engine, ghost, Quat.Identity, Project, (id, node) => true);
        Assert.NotNull(seen);
        Assert.Equal("node_stack_bottom", seen!.Value.ParentNode.Key);

        var asked = new List<string>();
        var hiddenBottom = EditorPlacement.FindStackCandidate(draft, lookup, PoseOf, engine, ghost, Quat.Identity, Project, (id, node) =>
        {
            asked.Add(id + "/" + node.Key);
            return node.Key != "node_stack_bottom";
        });
        Assert.Null(hiddenBottom);
        Assert.Contains(tankId + "/node_stack_bottom", asked);

        // No function: every node is offered, as before.
        Assert.NotNull(EditorPlacement.FindStackCandidate(draft, lookup, PoseOf, engine, ghost, Quat.Identity, Project));
    }

    [Fact]
    public void The_visibility_function_is_only_asked_about_nodes_in_range()
    {
        var tank = Part("tankB", " node_stack_top = 0,1,0,0,1,0,1\n node_stack_bottom = 0,-1,0,0,-1,0,1");
        var engine = Part("engineB", " node_stack_top = 0,0.5,0,0,1,0,1", "1,0,1,1,0");
        var draft = new EditorAssemblyDraft();
        draft.PlaceRoot("tankB");
        Pose? PoseOf(string id) => draft.TryGetEntry(id, out var e) ? e.AssemblyPose : null;
        Func<string, PartDefinition?> lookup = n => new[] { tank, engine }.FirstOrDefault(p => p.Name == n);
        (double, double)? Project(Vec3 p) => (p.X * 100, p.Y * 100);
        var asked = 0;
        // The cursor is far to one side: nothing is in range, so nothing is cast.
        Assert.Null(EditorPlacement.FindStackCandidate(draft, lookup, PoseOf, engine, new Vec3(30, 0, 0), Quat.Identity, Project, (id, node) =>
        {
            asked++;
            return true;
        }));
        Assert.Equal(0, asked);
    }
}
