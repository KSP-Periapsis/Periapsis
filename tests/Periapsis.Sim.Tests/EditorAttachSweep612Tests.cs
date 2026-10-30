// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 612: sweeps for two owner reports (a service bay's top node took no part; the Poodle-class engine could not be dropped loose), run on the shared placement rules with a screen projection.</summary>
[Trait("Tier", "Install")]
public class EditorAttachSweep612Tests
{
    private static string? Install => Periapsis.Data.Tests.KspCorpus.InstallRoot;
    private readonly Xunit.Abstractions.ITestOutputHelper _out;
    public EditorAttachSweep612Tests(Xunit.Abstractions.ITestOutputHelper o) => _out = o;

    private const double PixelsPerMetre = 60.0;
    private static (double X, double Y)? Project(Vec3 p) => (p.X * PixelsPerMetre, -p.Y * PixelsPerMetre);

    private static PartCatalogue Catalogue() => InstallCache.PartCatalogueFrom(Path.Combine(Install!, "GameData")).Item1;

    /// <summary>Every bay (a part with ModuleCargoBay), every stack node, every kind of held part, several rotations and offsets: the node is the one offered.</summary>
    [InstallFact]
    public void Every_bay_node_takes_a_held_part_held_on_it()
    {
        if (Install is null)
            return;
        var cat = Catalogue();
        Func<string, PartDefinition?> lookup = n => cat.TryGet(n, out var d) ? d : null;
        var bays = cat.Parts.Where(EditorPlacement.IsCargoBay).ToList();
        var failures = new List<string>();
        var tried = 0;
        var rotations = new[]
        {
            Quat.Identity,
            Quat.FromAxisAngle(Vec3.UnitX, System.Math.PI),
            Quat.FromAxisAngle(Vec3.UnitZ, System.Math.PI / 2),
            Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2),
        };
        foreach (var bay in bays)
        {
            foreach (var bayRotation in rotations)
            {
                var draft = new EditorAssemblyDraft();
                var rootId = draft.PlaceRoot(bay.Name);
                draft.TryGetEntry(rootId, out var rootEntry);
                var pose = new Pose(Vec3.Zero, bayRotation);
                draft.MoveWholeCraft(pose);
                Pose? PoseOf(string id) => draft.TryGetEntry(id, out var e) ? e.AssemblyPose : null;
                var parentPose = PoseOf(rootId)!.Value;
                // The inner nodes (top2, bottom2) are meant for parts held inside the bay and are judged by plan 549's tests; the outer ones are what the report is about.
                foreach (var node in bay.GetAttachmentNodes().Where(n => AttachmentNode.IsStackKey(n.Key) && (n.Key == "node_stack_top" || n.Key == "node_stack_bottom")))
                {
                    var nodeWorld = parentPose.TransformPoint(EditorPlacement.Position(node));
                    var dirWorld = parentPose.Rotation.Rotate(EditorPlacement.Direction(node)).Normalized;
                    foreach (var held in cat.Parts.Where(p => p.GetAttachmentNodes().Count(n => AttachmentNode.IsStackKey(n.Key)) is >= 1 and <= 2 && p.AttachRules is { Length: 5 }))
                    {
                        foreach (var offset in new[] { 0.0, 0.05, 0.15 })
                        {
                            // The held part is turned so that its mating node faces the parent node (as a snap would leave it), then lifted off along the node direction.
                            if (!EditorPlacement.TryGetMatingNode(held.GetAttachmentNodes(), node, out var child, Quat.Identity, parentPose.Rotation))
                                continue;
                            var rot = EditorPlacement.AlignNodeToDirection(Quat.Identity, EditorPlacement.Direction(child).Normalized, -dirWorld);
                            var ghost = nodeWorld + dirWorld * offset - rot.Rotate(EditorPlacement.Position(child));
                            var verdict = EditorPlacement.EvaluateStackMate(held, bay, node, false, rot, parentPose.Rotation);
                            if (!verdict.IsLegal)
                                continue;
                            tried++;
                            var found = EditorPlacement.FindStackCandidate(draft, lookup, PoseOf, held, ghost, rot, Project);
                            // A different node of the same bay may be nearer on screen (the inner node 5 cm away): accept only the node asked for, or an inner node when the cursor is nearer it.
                            if (found is not { } f || f.ParentNode.Key != node.Key)
                                failures.Add($"{bay.Name} rot{Array.IndexOf(rotations, bayRotation)} node {node.Key} held {held.Name} +{offset}: {(found is { } g ? g.ParentNode.Key : "none")}");
                        }
                    }
                }
            }
        }
        _out.WriteLine($"{bays.Count} bays, {tried} held cases, {failures.Count} failures");
        foreach (var f in failures.Take(60))
            _out.WriteLine(f);
        Assert.True(failures.Count == 0, failures.Count + " failures, first: " + failures.FirstOrDefault());
    }

    /// <summary>The Poodle-class engine dropped loose: on a grid of cursor positions around a craft, for each rotation, the share of positions where the hover offers no snap (a loose drop), against a tank and another engine.</summary>
    [InstallFact]
    public void The_poodle_class_engine_can_be_dropped_loose_as_well_as_other_parts()
    {
        if (Install is null)
            return;
        var cat = Catalogue();
        Func<string, PartDefinition?> lookup = n => cat.TryGet(n, out var d) ? d : null;
        var rotations = new[]
        {
            Quat.Identity,
            Quat.FromAxisAngle(Vec3.UnitX, System.Math.PI),
            Quat.FromAxisAngle(Vec3.UnitZ, System.Math.PI / 2),
            Quat.FromAxisAngle(Vec3.UnitX, System.Math.PI / 2),
        };
        var shares = new Dictionary<string, double>();
        foreach (var name in new[] { "liquidEngine2-2_v2", "liquidEngine2_v2", "liquidEngine", "fuelTank", "Size3SmallTank", "mk1pod_v2" })
        {
            if (!cat.TryGet(name, out var held))
                continue;
            var draft = new EditorAssemblyDraft();
            var root = draft.PlaceRoot("mk1pod_v2");
            if (cat.TryGet("fuelTank", out var tank) && cat.TryGet("mk1pod_v2", out var pod))
            {
                var podBottom = pod.GetAttachmentNodes().First(n => n.Key == "node_stack_bottom");
                var tankTop = tank.GetAttachmentNodes().First(n => n.Key == "node_stack_top");
                draft.AttachAt(root, podBottom, "fuelTank", tankTop, new Pose(new Vec3(0, EditorPlacement.Position(podBottom).Y - EditorPlacement.Position(tankTop).Y, 0), Quat.Identity), null);
            }
            Pose? PoseOf(string id) => draft.TryGetEntry(id, out var e) ? e.AssemblyPose : null;
            var loose = 0;
            var total = 0;
            foreach (var rot in rotations)
            {
                for (var x = -12.0; x <= 12.0; x += 0.5)
                {
                    for (var y = -8.0; y <= 8.0; y += 0.5)
                    {
                        total++;
                        var found = EditorPlacement.FindStackCandidate(draft, lookup, PoseOf, held, new Vec3(x, y, 0), rot, Project);
                        if (found is null)
                            loose++;
                    }
                }
            }
            shares[name] = loose / (double)total;
            _out.WriteLine($"{name}: loose at {loose} of {total} cursor positions ({100.0 * loose / total:F0} %)");
        }
        Assert.True(shares.TryGetValue("liquidEngine2-2_v2", out var poodle) && poodle > 0.3, "the Poodle-class engine has a loose region on the grid");
        // Not worse than the plain tank by more than a factor of two.
        Assert.True(poodle >= 0.5 * shares["fuelTank"], "the Poodle's loose share is much smaller than a tank's");
    }

    /// <summary>A loose drop (no candidate) of every engine, rotated, with radial symmetry on, adds one part and leaves the craft as it was.</summary>
    [InstallFact]
    public void Engines_dropped_loose_rotated_with_symmetry_add_one_part_outside_the_craft()
    {
        if (Install is null)
            return;
        var cat = Catalogue();
        Func<string, PartDefinition?> lookup = n => cat.TryGet(n, out var d) ? d : null;
        var failures = new List<string>();
        foreach (var part in cat.Parts.Where(p => p.Name.Contains("ngine", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("liquid", StringComparison.OrdinalIgnoreCase)))
        {
            foreach (var count in new[] { 1, 2, 3, 4 })
            {
                foreach (var rot in new[] { Quat.Identity, Quat.FromAxisAngle(Vec3.UnitX, System.Math.PI), Quat.FromAxisAngle(Vec3.UnitZ, System.Math.PI / 2) })
                {
                    var draft = new EditorAssemblyDraft();
                    var root = draft.PlaceRoot("mk1pod_v2");
                    draft.RadialCount = count;
                    var before = draft.Entries.Count;
                    EditorPlacement.Commit(draft, lookup, new EditorInHand(part), null, new Pose(new Vec3(6, 1, 0), rot), null, Vec3.UnitY, _ => null);
                    if (draft.Entries.Count != before + 1 || draft.IsConnectedToRoot(draft.Entries[^1].EntryId) || draft.CopyConnectedToRoot().Entries.Count != before)
                        failures.Add($"{part.Name} count {count}");
                }
            }
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures.Take(20)));
    }
}
