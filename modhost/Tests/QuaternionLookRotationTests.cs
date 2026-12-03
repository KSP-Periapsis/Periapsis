// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2140: the stand-in's <c>Quaternion.LookRotation</c> for a forward parallel to up. KIS turns an attach node by <c>LookRotation(node.orientation)</c>; a
/// bottom node points down, so its forward is parallel to the default up. Unity gives <c>Euler(90, 0, 0)</c> for down and <c>Euler(-90, 0, 0)</c> for up, both
/// keeping the X axis. The old fallback crossed with the X axis and gave a quarter turn about the node's own axis instead.
/// </summary>
public sealed class QuaternionLookRotationTests
{
    private static bool SameRotation(Quaternion a, Quaternion b) => Mathf.Abs(Quaternion.Dot(a, b)) > 0.99999f;

    private static bool Near(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 1e-8f;

    [Fact]
    public void Look_rotation_for_down_is_euler_90_about_x_and_keeps_the_x_axis()
    {
        var q = Quaternion.LookRotation(Vector3.down);
        Assert.True(SameRotation(q, Quaternion.Euler(90, 0, 0)), $"got {q}");
        Assert.True(Near(q * Vector3.forward, Vector3.down), "forward is down");
        Assert.True(Near(q * Vector3.right, Vector3.right), "the X axis stays X");
    }

    [Fact]
    public void Look_rotation_for_up_is_euler_minus_90_about_x_and_keeps_the_x_axis()
    {
        var q = Quaternion.LookRotation(Vector3.up);
        Assert.True(SameRotation(q, Quaternion.Euler(-90, 0, 0)), $"got {q}");
        Assert.True(Near(q * Vector3.forward, Vector3.up), "forward is up");
        Assert.True(Near(q * Vector3.right, Vector3.right), "the X axis stays X");
    }

    [Fact]
    public void Negative_control_the_old_fallback_turned_the_x_axis_away_from_right_for_down()
    {
        // The old branch's right axis was Cross(Vector3.right, forward): for down that is -Z, so its X axis left the right-hand direction.
        var oldRight = Vector3.Cross(Vector3.right, Vector3.down).normalized;
        Assert.False(Near(oldRight, Vector3.right), "the old fallback's right axis is not the X axis");
    }

    [Fact]
    public void A_non_degenerate_look_rotation_is_unchanged()
    {
        // Forward along X and along a diagonal: the case the fallback never touches.
        var qx = Quaternion.LookRotation(Vector3.right);
        Assert.True(SameRotation(qx, Quaternion.Euler(0, 90, 0)), $"got {qx}");
        var diag = new Vector3(1, 0, 1).normalized;
        var qd = Quaternion.LookRotation(diag);
        Assert.True(Near(qd * Vector3.forward, diag), "forward maps to the requested direction");
    }
}
