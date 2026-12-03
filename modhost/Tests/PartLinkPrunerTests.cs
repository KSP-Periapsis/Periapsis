// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1880: a link from a surviving part to a part that left its vessel (or was destroyed) is cleared, so a mod's fuel simulation finds only the
/// vessel's own parts. Links among the vessel's parts are kept.
/// </summary>
[Collection("NativeWorld")]
public sealed class PartLinkPrunerTests
{
    private static Part MakePart(string name) => new UnityEngine.GameObject(name).AddComponent<Part>();

    private static void StackLink(Part a, Part b)
    {
        a.attachNodes.Add(new AttachNode { id = "top", owner = a, attachedPart = b, nodeType = AttachNode.NodeType.Stack });
        b.attachNodes.Add(new AttachNode { id = "bottom", owner = b, attachedPart = a, nodeType = AttachNode.NodeType.Stack });
    }

    [Fact]
    public void A_link_to_a_part_that_left_the_vessel_is_cleared_and_a_link_within_it_is_kept()
    {
        var tank = MakePart("tank");
        var engine = MakePart("engine");
        var gone = MakePart("gone");
        StackLink(tank, engine);
        StackLink(tank, gone);
        tank.parent = gone;
        tank.children.Add(gone);
        tank.fuelLookupTargets.Add(gone);
        tank.fuelLookupTargets.Add(engine);

        var cleared = PartLinkPruner.Prune(new[] { tank, engine });

        Assert.Equal(4, cleared); // the node, the parent, the child, one lookup target
        Assert.Contains(tank.attachNodes, n => n.attachedPart == engine);
        Assert.DoesNotContain(tank.attachNodes, n => n.attachedPart == gone);
        Assert.Null(tank.parent);
        Assert.Empty(tank.children);
        Assert.Equal(new[] { engine }, tank.fuelLookupTargets);
    }

    [Fact]
    public void A_destroyed_part_is_a_link_outside_the_vessel_even_though_it_is_the_same_object()
    {
        var tank = MakePart("tank");
        var engine = MakePart("engine");
        StackLink(tank, engine);
        UnityEngine.Object.DestroyImmediate(engine.gameObject);

        var cleared = PartLinkPruner.Prune(new[] { tank, engine });

        Assert.Equal(1, cleared);
        Assert.Null(tank.attachNodes[0].attachedPart);
    }

    [Fact]
    public void A_surface_link_to_a_part_outside_the_vessel_is_cleared()
    {
        var tank = MakePart("tank");
        var radial = MakePart("radial");
        tank.srfAttachNode.attachedPart = radial;

        var cleared = PartLinkPruner.Prune(new[] { tank });

        Assert.Equal(1, cleared);
        Assert.Null(tank.srfAttachNode.attachedPart);
    }

    [Fact]
    public void A_vessel_with_only_its_own_links_is_left_unchanged()
    {
        var tank = MakePart("tank");
        var engine = MakePart("engine");
        StackLink(tank, engine);
        tank.parent = engine;

        var cleared = PartLinkPruner.Prune(new[] { tank, engine });

        Assert.Equal(0, cleared);
        Assert.Same(engine, tank.parent);
        Assert.Same(engine, tank.attachNodes[0].attachedPart);
    }
}
