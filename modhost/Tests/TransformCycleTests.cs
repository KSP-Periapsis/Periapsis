// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1781: a transform parented to its own descendant (or to itself) is refused by both <c>SetParent</c> overloads. The
/// two-argument overload had no guard, and a cycle makes every hierarchy walk (<c>activeInHierarchy</c>) run forever.
/// </summary>
[Collection("NativeWorld")]
public sealed class TransformCycleTests
{
    [Fact]
    public void SetParent_with_the_position_flag_refuses_a_descendant_and_itself()
    {
        var root = new GameObject("cycle-root").transform;
        var child = new GameObject("cycle-child").transform;
        child.SetParent(root, false);
        root.SetParent(child, false); // root is the child's parent: a cycle, refused
        Assert.Null(root.parent);
        Assert.Same(root, child.parent);
        root.SetParent(root, false); // itself, refused
        Assert.Null(root.parent);
    }

    [Fact]
    public void SetParent_with_one_argument_refuses_a_descendant()
    {
        var root = new GameObject("cycle-root-2").transform;
        var child = new GameObject("cycle-child-2").transform;
        child.parent = root;
        root.parent = child; // refused
        Assert.Null(root.parent);
        Assert.Same(root, child.parent);
    }
}
