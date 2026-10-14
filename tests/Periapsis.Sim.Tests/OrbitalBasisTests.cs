// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Tests;

public class OrbitalBasisTests
{
    [Fact]
    public void Unit_lengths_and_mutual_orthogonality()
    {
        var r = new Vec3(7e6, 1e6, 5e5);
        var v = new Vec3(-500, 7200, 200);
        var b = OrbitalBasis.FromState(r, v);

        Assert.Equal(1.0, b.Prograde.Magnitude, precision: 12);
        Assert.Equal(1.0, b.Normal.Magnitude, precision: 12);
        Assert.Equal(1.0, b.Radial.Magnitude, precision: 12);

        AssertNearZero(Vec3.Dot(b.Prograde, b.Normal));
        AssertNearZero(Vec3.Dot(b.Prograde, b.Radial));
        AssertNearZero(Vec3.Dot(b.Normal, b.Radial));
    }

    [Fact]
    public void Prograde_parallel_to_velocity()
    {
        var r = new Vec3(8e6, 0, 0);
        var v = new Vec3(100, 7000, -50);
        var b = OrbitalBasis.FromState(r, v);
        var vHat = v.Normalized;
        Assert.Equal(vHat.X, b.Prograde.X, precision: 12);
        Assert.Equal(vHat.Y, b.Prograde.Y, precision: 12);
        Assert.Equal(vHat.Z, b.Prograde.Z, precision: 12);
    }

    [Fact]
    public void Circular_equatorial_normal_along_plus_z_radial_outward()
    {
        // r along +X, v along +Y → h along +Z
        var r = new Vec3(7e6, 0, 0);
        var v = new Vec3(0, 7500, 0);
        var b = OrbitalBasis.FromState(r, v);

        Assert.Equal(0, b.Normal.X, precision: 12);
        Assert.Equal(0, b.Normal.Y, precision: 12);
        Assert.True(b.Normal.Z > 0.99);

        // Radial = P × N should be +X (outward)
        Assert.True(b.Radial.X > 0.99);
        Assert.Equal(0, b.Radial.Y, precision: 10);
        Assert.Equal(0, b.Radial.Z, precision: 10);

        // Prograde along +Y
        Assert.Equal(0, b.Prograde.X, precision: 12);
        Assert.True(b.Prograde.Y > 0.99);
    }

    [Fact]
    public void ToInertial_linear_combination()
    {
        var r = new Vec3(7e6, 0, 0);
        var v = new Vec3(0, 7500, 0);
        var b = OrbitalBasis.FromState(r, v);
        var dv = b.ToInertial(10, 20, 30);
        var expected = b.Prograde * 10 + b.Normal * 20 + b.Radial * 30;
        Assert.Equal(expected.X, dv.X, precision: 12);
        Assert.Equal(expected.Y, dv.Y, precision: 12);
        Assert.Equal(expected.Z, dv.Z, precision: 12);
    }

    [Fact]
    public void Degenerate_radial_trajectory_throws()
    {
        var r = new Vec3(1e7, 0, 0);
        var v = new Vec3(1000, 0, 0); // parallel to r
        Assert.Throws<ArgumentException>(() => OrbitalBasis.FromState(r, v));
    }

    private static void AssertNearZero(double x) =>
        Assert.True(System.Math.Abs(x) < 1e-12, $"expected ~0, got {x}");
}
