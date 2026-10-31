// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 528: every part whose attach rules allow a surface mount can be surface mounted, and a surface-mounted part shows no free marker on the node it used.</summary>
public class SurfaceAttach528Tests
{
    private readonly ITestOutputHelper _out;

    public SurfaceAttach528Tests(ITestOutputHelper output) => _out = output;

    private static PartCatalogue? Catalogue()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        return root == null ? null : InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData", "Squad", "Parts")).Catalogue;
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Every_part_that_allows_a_surface_attach_can_be_mounted_on_a_tank()
    {
        var cat = Catalogue();
        Assert.NotNull(cat);
        var tank = cat.ByName["fuelTank"];
        var failures = new List<string>();
        var checkedCount = 0;
        foreach (var part in cat.ByName.Values)
        {
            if (part.AttachRules is not { Length: 5 } rules || !rules[1])
                continue;
            if (!EditorPlacement.TryGetSurfaceNode(part.GetAttachmentNodes(), out _))
                continue;
            checkedCount++;
            if (!EditorSurfaceAttach.EvaluateMount(part, tank, out _, out _, out var reason))
                failures.Add(part.Name + ": " + reason);
        }
        _out.WriteLine($"{checkedCount} surface-attachable parts, {failures.Count} refused");
        Assert.True(checkedCount > 100);
        Assert.Empty(failures);
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Every_surface_attachable_part_mounts_on_every_part_that_accepts_surface_attachments()
    {
        var cat = Catalogue();
        Assert.NotNull(cat);
        Assert.True(EditorSurfaceAttach.EvaluateMount(cat.ByName["SurfAntenna"], cat.ByName["batteryBankMini"], out _, out _, out var why), why);
        var failures = new List<string>();
        var pairs = 0;
        foreach (var held in cat.ByName.Values)
        {
            if (held.AttachRules is not { Length: 5 } hr || !hr[1] || !EditorPlacement.TryGetSurfaceNode(held.GetAttachmentNodes(), out _))
                continue;
            foreach (var parent in cat.ByName.Values)
            {
                if (parent.AttachRules is not { Length: 5 } pr || !pr[3])
                    continue;
                pairs++;
                if (!EditorSurfaceAttach.EvaluateMount(held, parent, out _, out _, out var reason))
                    failures.Add($"{held.Name} on {parent.Name}: {reason}");
            }
        }
        _out.WriteLine($"{pairs} pairs, {failures.Count} refused");
        Assert.True(pairs > 10000);
        Assert.Empty(failures);
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void A_surface_mounted_part_shows_no_free_stack_node_on_the_node_it_used()
    {
        var cat = Catalogue();
        Assert.NotNull(cat);
        var tank = cat.ByName["fuelTank"];
        var tankSurface = new AttachmentNode("node_attach", 0, 0, 0, 0, 1, 0, null);
        var checkedCount = 0;
        var withCoincident = 0;
        var failures = new List<string>();
        foreach (var part in cat.ByName.Values)
        {
            if (part.AttachRules is not { Length: 5 } rules || !rules[1] || !EditorPlacement.TryGetSurfaceNode(part.GetAttachmentNodes(), out var surface))
                continue;
            var draft = new EditorAssemblyDraft();
            var rootId = draft.InsertRoot("fuelTank", new Periapsis.Sim.Math.Pose(Periapsis.Sim.Math.Vec3.Zero, Periapsis.Sim.Math.Quat.Identity), massTonnes: 1.0);
            var childId = draft.AttachAt(rootId, tankSurface, part.Name, surface, new Periapsis.Sim.Math.Pose(new Periapsis.Sim.Math.Vec3(1, 0, 0), Periapsis.Sim.Math.Quat.Identity), 1.0);
            Assert.True(draft.TryGetEntry(childId, out var entry));
            checkedCount++;
            foreach (var node in part.GetAttachmentNodes().Where(n => AttachmentNode.IsStackKey(n.Key)))
            {
                var onSurfaceNode = (EditorPlacement.Position(node) - EditorPlacement.Position(surface)).Magnitude < EditorPlacement.SameNodePointMetres;
                var used = EditorPlacement.IsStackNodeUsedBySurfaceMount(entry, part, node);
                if (onSurfaceNode)
                    withCoincident++;
                if (used != onSurfaceNode)
                    failures.Add($"{part.Name}.{node.Key}: used={used}, on the surface node={onSurfaceNode}");
            }
        }
        _out.WriteLine($"{checkedCount} parts mounted by surface, {withCoincident} stack nodes on their surface node");
        Assert.True(withCoincident > 10);
        Assert.Empty(failures);
    }

    [Trait("Tier", "Install")]
    [InstallTheory]
    [InlineData("commDish", true)]
    [InlineData("longAntenna", true)]
    [InlineData("fuelTank", false)]
    [InlineData("Decoupler_1", false)]
    public void A_part_whose_stack_node_is_its_surface_node_is_radial_first(string name, bool expected)
    {
        var cat = Catalogue();
        Assert.NotNull(cat);
        Assert.Equal(expected, EditorPlacement.IsRadialFirst(cat.ByName[name]));
    }

    [Fact]
    public void Plan537_a_part_picked_off_a_sloped_surface_mount_comes_up_upright_but_a_stack_part_keeps_its_rotation()
    {
        var tilt = Periapsis.Sim.Math.Quat.FromAxisAngle(Periapsis.Sim.Math.Vec3.UnitZ, System.Math.PI / 4);
        var pose = new Periapsis.Sim.Math.Pose(Periapsis.Sim.Math.Vec3.Zero, tilt);
        var surfaceMounted = new EditorAssemblyDraftEntry("a", "x", pose, "p", "node_attach", "node_attach", 1.0);
        var stacked = new EditorAssemblyDraftEntry("b", "x", pose, "p", "top", "bottom", 1.0);
        var up = EditorPlacement.PickupBaseRotation(surfaceMounted).Rotate(Periapsis.Sim.Math.Vec3.UnitY);
        Assert.True((up - Periapsis.Sim.Math.Vec3.UnitY).Magnitude < 1e-9);
        var kept = EditorPlacement.PickupBaseRotation(stacked).Rotate(Periapsis.Sim.Math.Vec3.UnitY);
        Assert.True((kept - tilt.Rotate(Periapsis.Sim.Math.Vec3.UnitY)).Magnitude < 1e-9);
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void The_relay_dish_has_a_surface_node_and_mounts()
    {
        var cat = Catalogue();
        Assert.NotNull(cat);
        var dish = cat.ByName["commDish"];
        _out.WriteLine(string.Join(", ", dish.GetAttachmentNodes().Select(n => n.Key)) + " rules " + EditorPlacement.RulesText(dish.AttachRules));
        Assert.True(EditorPlacement.TryGetSurfaceNode(dish.GetAttachmentNodes(), out _));
        Assert.True(EditorSurfaceAttach.EvaluateMount(dish, cat.ByName["fuelTank"], out _, out _, out var reason), reason);
    }
}
