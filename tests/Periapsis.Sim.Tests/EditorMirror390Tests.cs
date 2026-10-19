// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 390: Mirror is the reflection opposite the aim, Radial is the rotation about the parent's axis.</summary>
public class EditorMirror390Tests
{
    private static void Near(Vec3 e, Vec3 a) => Assert.True((e - a).Magnitude < 1e-6, $"expected {e.X:F3},{e.Y:F3},{e.Z:F3} got {a.X:F3},{a.Y:F3},{a.Z:F3}");

    private static (EditorAssemblyDraft Draft, string Tank) Standing(EditorFacility f, EditorSymmetryMethod m, int count)
    {
        var draft = new EditorAssemblyDraft(f);
        var tank = draft.PlaceRoot("tankA");
        draft.ToolMethod = m;
        draft.RadialCount = count;
        return (draft, tank);
    }

    private static Pose Wing(double angleDegrees, double tiltDegrees)
    {
        var a = angleDegrees * System.Math.PI / 180.0;
        var pos = new Vec3(0.5 * System.Math.Cos(a), -1, 0.5 * System.Math.Sin(a));
        // local +X outward (the mount axis), then a tilt about the mount axis (X): a wing tilted up.
        var rot = (Quat.FromAxisAngle(Vec3.UnitY, -a) * Quat.FromAxisAngle(Vec3.UnitX, tiltDegrees * System.Math.PI / 180.0)).Normalized;
        return new Pose(pos, rot);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(37)]
    [InlineData(90)]
    [InlineData(150)]
    [InlineData(251)]
    public void Vab_mirror_twin_is_exactly_opposite_the_aim_and_reflected(double azimuth)
    {
        var (draft, tank) = Standing(EditorFacility.VAB, EditorSymmetryMethod.Mirror, 2);
        var primary = Wing(azimuth, 20);
        var twin = Assert.Single(EditorSymmetryCopies.Collect(draft, tank, true, primary, Vec3.UnitY, null, true, new Vec3(1, 0, 0))).Pose;
        Near(new Vec3(-primary.Position.X, primary.Position.Y, -primary.Position.Z), twin.Position);
        // The mount axis points outward at the twin; the fore/aft (the parent's axis) is kept.
        var outward = new Vec3(twin.Position.X, 0, twin.Position.Z).Normalized;
        Near(outward, twin.Rotation.Rotate(Vec3.UnitX));
        // Reflected, not rotated: the part's other axes are the mirror image across the plane (normal = the aim direction).
        var n = new Vec3(primary.Position.X, 0, primary.Position.Z).Normalized;
        Vec3 Refl(Vec3 v) => v - n * (2 * Vec3.Dot(v, n));
        Near(Refl(primary.Rotation.Rotate(Vec3.UnitY)), twin.Rotation.Rotate(Vec3.UnitY));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(37)]
    [InlineData(251)]
    public void Radial_2x_is_the_half_turn_about_the_axis_not_a_reflection(double azimuth)
    {
        var (draft, tank) = Standing(EditorFacility.VAB, EditorSymmetryMethod.Radial, 2);
        var primary = Wing(azimuth, 20);
        var twin = Assert.Single(EditorSymmetryCopies.Collect(draft, tank, true, primary, Vec3.UnitY, null, true, new Vec3(1, 0, 0))).Pose;
        var half = Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI);
        Near(half.Rotate(primary.Position), twin.Position);
        // The same part, turned: every local axis image is the half turn of the primary's.
        foreach (var axis in new[] { Vec3.UnitX, Vec3.UnitY, Vec3.UnitZ })
            Near(half.Rotate(primary.Rotation.Rotate(axis)), twin.Rotation.Rotate(axis));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void Radial_n_rotates_evenly_about_the_axis(int n)
    {
        var (draft, tank) = Standing(EditorFacility.VAB, EditorSymmetryMethod.Radial, n);
        var primary = Wing(30, 20);
        var copies = EditorSymmetryCopies.Collect(draft, tank, true, primary, Vec3.UnitY, null, true, new Vec3(1, 0, 0));
        Assert.Equal(n - 1, copies.Count);
        for (var k = 1; k < n; k++)
        {
            var turn = Quat.FromAxisAngle(Vec3.UnitY, -2 * System.Math.PI * k / n);
            Near(turn.Rotate(primary.Position), copies[k - 1].Pose.Position);
        }
    }

    [Fact]
    public void Mirror_count_is_clamped_to_two_and_defaults_follow_the_facility()
    {
        Assert.Equal(EditorSymmetryMethod.Mirror, new EditorAssemblyDraft(EditorFacility.SPH).ToolMethod);
        Assert.Equal(EditorSymmetryMethod.Radial, new EditorAssemblyDraft(EditorFacility.VAB).ToolMethod);
        var d = new EditorAssemblyDraft(EditorFacility.VAB) { RadialCount = 4 };
        d.ToggleMethod();
        Assert.Equal(EditorSymmetryMethod.Mirror, d.ToolMethod);
        Assert.Equal(2, d.RadialCount);
    }

    [Fact]
    public void Sph_mirror_stays_across_the_centre_plane()
    {
        var (draft, tank) = Standing(EditorFacility.SPH, EditorSymmetryMethod.Mirror, 2);
        var primary = Wing(0, 0);
        var twin = Assert.Single(EditorSymmetryCopies.Collect(draft, tank, true, primary, Vec3.UnitY, null, true, new Vec3(1, 0, 0))).Pose;
        Near(new Vec3(-0.5, -1, 0), twin.Position);
    }
}
