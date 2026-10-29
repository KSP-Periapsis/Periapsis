// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 739: the relative ascending and descending nodes of two orbits about one body, and their relative inclination.</summary>
public sealed class RelativeNodes739Tests
{
    private const double Mu = 3.5316e12;

    [Theory]
    [InlineData(0.0)]
    [InlineData(1.3)]
    [InlineData(4.0)]
    public void The_nodes_are_on_the_line_both_planes_share_and_the_ascending_one_rises_through_the_target_plane(double meanAnomaly)
    {
        var self = new OrbitalElements(800_000.0, 0.1, 0.0, 0.7, 0.0, meanAnomaly, 0.0, 2);
        var inclination = 30.0 * System.Math.PI / 180.0;
        var targetNormal = new Vec3(0.0, -System.Math.Sin(inclination), System.Math.Cos(inclination)) * 1e12;
        var nodes = RelativeNodes.Compute(Mu, self, targetNormal, 0.0)!.Value;
        Assert.Equal(inclination, nodes.RelativeInclinationRadians, 1e-9);
        foreach (var p in new[] { nodes.AscendingPosition, nodes.DescendingPosition })
        {
            Assert.True(System.Math.Abs(p.Z) < 1e-3);
            Assert.True(System.Math.Abs(p.Y) < 1e-3);
            Assert.True(System.Math.Abs(Vec3.Dot(p, targetNormal.Normalized)) < 1e-3);
        }
        Assert.True(nodes.AscendingPosition.X * nodes.DescendingPosition.X < 0.0);
        // Moving through the ascending node, the vessel goes to the positive side of the target's plane.
        var nu = System.Math.Atan2(nodes.AscendingPosition.Y, nodes.AscendingPosition.X) - 0.7;
        var velocity = TwoBody.StateFromTrueAnomaly(Mu, self, nu).Velocity;
        Assert.True(Vec3.Dot(velocity, targetNormal.Normalized) > 0.0);
    }

    [Fact]
    public void Coplanar_or_open_orbits_have_no_nodes()
    {
        var self = new OrbitalElements(800_000.0, 0.1, 0.0, 0.0, 0.0, 0.0, 0.0, 2);
        Assert.Null(RelativeNodes.Compute(Mu, self, new Vec3(0.0, 0.0, 1e12), 0.0));
        var open = new OrbitalElements(-800_000.0, 1.5, 0.0, 0.0, 0.0, 0.0, 0.0, 2);
        Assert.Null(RelativeNodes.Compute(Mu, open, new Vec3(0.0, 1e12, 1e12), 0.0));
    }
}
