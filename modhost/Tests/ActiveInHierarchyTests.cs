// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2085: <c>activeInHierarchy</c> keeps its answer until an object is reparented, switched on or off, or destroyed. Each case reads the answer
/// first (so it is kept), changes one thing, and reads again: the second read must be what a fresh walk up the parents gives.
/// </summary>
[Collection("NativeWorld")]
public sealed class ActiveInHierarchyTests
{
    [Fact]
    public void An_ancestor_switched_off_and_on_is_seen_by_a_kept_answer()
    {
        var root = new GameObject("aih-root");
        var middle = new GameObject("aih-middle");
        var leaf = new GameObject("aih-leaf");
        middle.transform.parent = root.transform;
        leaf.transform.parent = middle.transform;
        Assert.True(leaf.activeInHierarchy);
        Assert.True(leaf.activeInHierarchy);
        root.SetActive(false);
        Assert.False(leaf.activeInHierarchy);
        root.SetActive(true);
        Assert.True(leaf.activeInHierarchy);
    }

    [Fact]
    public void A_move_under_an_inactive_parent_and_back_is_seen_by_a_kept_answer()
    {
        var off = new GameObject("aih-off");
        off.SetActive(false);
        var on = new GameObject("aih-on");
        var child = new GameObject("aih-child");
        child.transform.parent = on.transform;
        Assert.True(child.activeInHierarchy);
        child.transform.SetParent(off.transform, false);
        Assert.False(child.activeInHierarchy);
        child.transform.SetParent(on.transform, true);
        Assert.True(child.activeInHierarchy);
    }

    [Fact]
    public void A_parent_set_to_the_one_it_has_keeps_the_hierarchy_counter()
    {
        var parent = new GameObject("aih-same-parent");
        var child = new GameObject("aih-same-child");
        child.transform.parent = parent.transform;
        var before = Transform.ParentVersion;
        child.transform.parent = parent.transform;
        Assert.Equal(before, Transform.ParentVersion);
    }

    [Fact]
    public void A_destroyed_object_or_transform_drops_the_kept_answers()
    {
        // A destroyed root: the walk finds no transform and answers true, as before the answer was kept.
        var root = new GameObject("aih-destroyed-root");
        root.SetActive(false);
        Assert.False(root.activeInHierarchy);
        UnityEngine.Object.DestroyImmediate(root);
        Assert.True(root.activeInHierarchy);

        // A destroyed transform in the middle of a chain: the walk from below stops there.
        var top = new GameObject("aih-top");
        top.SetActive(false);
        var mid = new GameObject("aih-mid");
        var low = new GameObject("aih-low");
        mid.transform.parent = top.transform;
        low.transform.parent = mid.transform;
        Assert.False(low.activeInHierarchy);
        UnityEngine.Object.DestroyImmediate(mid.transform);
        Assert.True(low.activeInHierarchy);
    }
}
