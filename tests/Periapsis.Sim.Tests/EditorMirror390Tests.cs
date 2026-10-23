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
    public void Vab_mirror_twin_is_the_reflection_across_the_plane_through_the_axis(double azimuth)
    {
        // Plan 558 replaces plan 390's "opposite the aim" (which was the half turn, i.e. Radial 2x): the plane is fixed (normal X), only the offset across it flips, forward (Z) and height stay.
        var (draft, tank) = Standing(EditorFacility.VAB, EditorSymmetryMethod.Mirror, 2);
        var primary = Wing(azimuth, 20);
        var copies = EditorSymmetryCopies.Collect(draft, tank, true, primary, Vec3.UnitY, null, true, new Vec3(1, 0, 0));
        if (System.Math.Abs(primary.Position.X) < 1e-4)
        {
            Assert.Empty(copies);
            return;
        }
        var twin = Assert.Single(copies).Pose;
        Near(new Vec3(-primary.Position.X, primary.Position.Y, primary.Position.Z), twin.Position);
        // The twin's mount axis points outward from the vessel axis on its own side.
        Assert.True(twin.Rotation.Rotate(Vec3.UnitX).X * twin.Position.X > 0);
        // Reflected, not rotated: a part moved forward on one side has its twin moved forward too.
        var forward = new Pose(primary.Position + new Vec3(0, 0, 0.3), primary.Rotation);
        var forwardTwin = Assert.Single(EditorSymmetryCopies.Collect(draft, tank, true, forward, Vec3.UnitY, null, true, new Vec3(1, 0, 0))).Pose;
        Near(new Vec3(0, 0, 0.3), forwardTwin.Position - twin.Position);
        var up = new Pose(primary.Position + new Vec3(0, 0.3, 0), primary.Rotation);
        var upTwin = Assert.Single(EditorSymmetryCopies.Collect(draft, tank, true, up, Vec3.UnitY, null, true, new Vec3(1, 0, 0))).Pose;
        Near(new Vec3(0, 0.3, 0), upTwin.Position - twin.Position);
        // Under Radial 2x the same move sends the twin the other way.
        draft.ToolMethod = EditorSymmetryMethod.Radial;
        var r0 = Assert.Single(EditorSymmetryCopies.Collect(draft, tank, true, primary, Vec3.UnitY, null, true, new Vec3(1, 0, 0))).Pose;
        var r1 = Assert.Single(EditorSymmetryCopies.Collect(draft, tank, true, forward, Vec3.UnitY, null, true, new Vec3(1, 0, 0))).Pose;
        Near(new Vec3(0, 0, -0.3), r1.Position - r0.Position);
    }

    [Fact]
    public void Sph_mirror_keeps_forward_moves_forward_and_flips_only_the_lateral_offset()
    {
        // Plan 558: the SPH's Mirror button is the vertical plane along the craft (the fuselage's axis is assembly Y, up is the hangar's vertical): along the axis and up stay, only the lateral offset flips.
        var up = EditorFacilityFrame.SphRoot.Inverse.Rotate(Vec3.UnitY);
        var lateral = Vec3.Cross(Vec3.UnitY, up).Normalized;
        var primary = new Pose(Vec3.UnitY * -1 + lateral * 0.6 + up * 0.1, Quat.Identity);
        Pose Twin(EditorSymmetryMethod m, Vec3 move)
        {
            var (draft, tank) = Standing(EditorFacility.SPH, m, 2);
            var p = new Pose(primary.Position + move, primary.Rotation);
            return Assert.Single(EditorSymmetryCopies.Collect(draft, tank, true, p, up, null, true, new Vec3(1, 0, 0))).Pose;
        }
        foreach (var move in new[] { Vec3.UnitY * 0.3, up * 0.3 })
        {
            var mirror = Twin(EditorSymmetryMethod.Mirror, move) .Position - Twin(EditorSymmetryMethod.Mirror, Vec3.Zero).Position;
            Near(move, mirror);
        }
        var mirrorBase = Twin(EditorSymmetryMethod.Mirror, Vec3.Zero).Position;
        Near(primary.Position - lateral * (2 * Vec3.Dot(primary.Position, lateral)), mirrorBase);
        // Radial 2x is the half turn about the axis: up flips as well as the lateral offset, along the axis stays.
        var r0 = Twin(EditorSymmetryMethod.Radial, Vec3.Zero).Position;
        Near(Vec3.UnitY * 0.3,Twin(EditorSymmetryMethod.Radial, Vec3.UnitY * 0.3).Position - r0);
        Near(up * -0.3, Twin(EditorSymmetryMethod.Radial, up * 0.3).Position - r0);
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
