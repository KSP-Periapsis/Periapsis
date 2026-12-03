// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1626: the census items added this slice that need no install: curves, gradients, matrices, the double rotation, action groups, the resource's
/// flow state and definition, the converter's time factor field.
/// </summary>
[Collection("NativeWorld")]
public sealed class StandInCurveTests
{
    [Fact]
    public void An_animation_curve_interpolates_and_clamps()
    {
        var c = AnimationCurve.Linear(0f, 0f, 2f, 10f);
        Assert.Equal(2, c.length);
        Assert.Equal(5f, c.Evaluate(1f), 4);
        Assert.Equal(0f, c.Evaluate(-1f), 4);
        Assert.Equal(10f, c.Evaluate(3f), 4);
        var flat = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 3f));
        Assert.Equal(2f, flat.Evaluate(0.5f), 4); // zero tangents: the smooth step's midpoint
        Assert.Equal(3f, flat[1].value, 4);
        Assert.Equal(1f, flat.keys[1].time, 4);
    }

    [Fact]
    public void A_gradient_blends_its_keys()
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.black, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        var mid = g.Evaluate(0.5f);
        Assert.Equal(0.5f, mid.r, 4);
        Assert.Equal(0.5f, mid.a, 4);
        Assert.Equal(1f, g.Evaluate(2f).r, 4);
    }

    [Fact]
    public void Matrices_and_double_rotations()
    {
        var m = Matrix4x4.Translate(new Vector3(1, 2, 3)) * Matrix4x4.Scale(new Vector3(2, 2, 2));
        var p = m.MultiplyPoint3x4(new Vector3(1, 1, 1));
        Assert.Equal(3f, p.x, 4);
        Assert.Equal(5f, p.z, 4);
        Assert.Equal(1f, Matrix4x4.identity[3, 3], 4);
        var q = QuaternionD.AngleAxis(90, new Vector3d(0, 1, 0));
        var v = q * new Vector3d(1, 0, 0);
        Assert.True(Math.Abs(v.x) < 1e-9 && Math.Abs(v.z + 1) < 1e-9, $"{v.x} {v.y} {v.z}"); // a left-handed turn about up: +X to -Z
        var twice = q * q * new Vector3d(1, 0, 0);
        Assert.True(Math.Abs(twice.x + 1) < 1e-9);
    }

    [Fact]
    public void Action_groups_resources_and_converters()
    {
        var groups = new ActionGroupList();
        groups.SetGroup(KSPActionGroup.Gear, true);
        Assert.True(groups[KSPActionGroup.Gear]);
        groups.ToggleGroup(KSPActionGroup.Gear);
        Assert.False(groups[KSPActionGroup.Gear]);
        groups.ToggleGroup(KSPActionGroup.Custom10);
        Assert.True(groups.groups[16]);
        var r = new PartResource { resourceName = "ElectricCharge" };
        r.flowState = false;
        Assert.False(new PartResource(r).flowState);
        Assert.Equal(0.0, new GameObject("c").AddComponent<ModuleResourceConverter>().lastTimeFactor, 9);
        Assert.Equal(1f, new ActionGroupList()[KSPActionGroup.None] ? 0f : 1f);
    }
}
