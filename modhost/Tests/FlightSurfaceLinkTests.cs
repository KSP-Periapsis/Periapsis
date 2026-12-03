// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1850: a flight child on its parent's surface is linked on its surface node only, as the editor's part tree has it. A stack link would let KER's
/// fuel search walk a radial tank as a stack neighbour (the stage 7 pool of 84 t against the editor's 12 t).
/// </summary>
[Collection("NativeWorld")]
public sealed class FlightSurfaceLinkTests
{
    private static Part MakePart(string name) => new UnityEngine.GameObject(name).AddComponent<Part>();

    [Fact]
    public void A_surface_child_is_linked_on_its_surface_node_and_not_as_a_stack_neighbour()
    {
        var tank = MakePart("tank");
        var radial = MakePart("radial");

        NativeModuleProvider.AdoptFlightChild(tank, radial, surface: true);

        Assert.Same(tank, radial.parent);
        Assert.Contains(radial, tank.children);
        Assert.Equal(AttachModes.SRF_ATTACH, radial.attachMode);
        Assert.Same(tank, radial.srfAttachNode.attachedPart);
        Assert.DoesNotContain(tank.attachNodes, n => n.attachedPart == radial);
        Assert.DoesNotContain(radial.attachNodes, n => n.attachedPart == tank);
    }

    [Fact]
    public void A_stack_child_is_linked_on_a_stack_node_on_both_sides()
    {
        var tank = MakePart("tank");
        var child = MakePart("child");

        NativeModuleProvider.AdoptFlightChild(tank, child, surface: false);

        Assert.Equal(AttachModes.STACK, child.attachMode);
        Assert.Contains(tank.attachNodes, n => n.attachedPart == child && n.nodeType == AttachNode.NodeType.Stack);
        Assert.Contains(child.attachNodes, n => n.attachedPart == tank && n.nodeType == AttachNode.NodeType.Stack);
    }
}
