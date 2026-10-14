// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

public class QuatPoseTests
{
    [Fact]
    public void Identity_leaves_vector_unchanged()
    {
        var v = new Vec3(1, 2, 3);
        var r = Quat.Identity.Rotate(v);
        Assert.Equal(v.X, r.X, precision: 12);
        Assert.Equal(v.Y, r.Y, precision: 12);
        Assert.Equal(v.Z, r.Z, precision: 12);
    }

    [Fact]
    public void Ninety_degrees_about_z()
    {
        var q = Quat.FromAxisAngle(Vec3.UnitZ, System.Math.PI / 2);
        var r = q.Rotate(Vec3.UnitX);
        Assert.Equal(0, r.X, precision: 9);
        Assert.Equal(1, r.Y, precision: 9);
        Assert.Equal(0, r.Z, precision: 9);
    }

    [Fact]
    public void Compose_two_poses()
    {
        var a = new Pose(new Vec3(1, 0, 0), Quat.Identity);
        var b = new Pose(new Vec3(0, 2, 0), Quat.Identity);
        var c = a.Compose(b);
        Assert.Equal(1, c.Position.X, precision: 12);
        Assert.Equal(2, c.Position.Y, precision: 12);
    }

    [Fact]
    public void Inverse_undoes_compose()
    {
        var q = Quat.FromAxisAngle(Vec3.UnitZ, System.Math.PI / 2);
        var p = new Pose(new Vec3(3, -1, 4), q);
        var ident = p.Compose(p.Inverse);
        Assert.Equal(0, ident.Position.X, precision: 9);
        Assert.Equal(0, ident.Position.Y, precision: 9);
        Assert.Equal(0, ident.Position.Z, precision: 9);
        Assert.Equal(0, ident.Rotation.X, precision: 9);
        Assert.Equal(0, ident.Rotation.Y, precision: 9);
        Assert.Equal(0, ident.Rotation.Z, precision: 9);
        Assert.Equal(1, ident.Rotation.W, precision: 9);
    }

    [Fact]
    public void Parse_craft_identity_rot()
    {
        var q = Quat.TryParseCraft("0,0,0,1");
        Assert.NotNull(q);
        Assert.Equal(0, q!.Value.X, precision: 12);
        Assert.Equal(0, q.Value.Y, precision: 12);
        Assert.Equal(0, q.Value.Z, precision: 12);
        Assert.Equal(1, q.Value.W, precision: 12);
    }
}
