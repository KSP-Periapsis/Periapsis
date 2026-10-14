// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Tests;

public class RelativePhaseTests
{
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(0, System.Math.PI / 2, System.Math.PI / 2)]
    [InlineData(0, System.Math.PI, System.Math.PI)]
    [InlineData(System.Math.PI / 2, 0, -System.Math.PI / 2)]
    public void Phase_angle_fixtures(double nuChaser, double nuTarget, double expected)
    {
        var phi = RelativePhase.PhaseAngle(nuChaser, nuTarget);
        Assert.Equal(expected, phi, precision: 12);
    }

    [Fact]
    public void Phase_from_states_coplanar_circular()
    {
        const double r = 1e7;
        // Chaser at +X, target at +Y (90° ahead)
        var r1 = new Vec3(r, 0, 0);
        var v1 = new Vec3(0, 1000, 0);
        var r2 = new Vec3(0, r, 0);
        var v2 = new Vec3(-1000, 0, 0);
        var phi = RelativePhase.PhaseAngleFromStates(r1, v1, r2, v2);
        Assert.Equal(System.Math.PI / 2, phi, precision: 9);
    }

    [Fact]
    public void Relative_state_chord_length_same_orbit()
    {
        const double mu = 1e14;
        const double a = 2e7;
        // Same circular orbit, Δν = 90°
        var el1 = new OrbitalElements(a, 0, 0, 0, 0, MeanAnomaly: 0, Epoch: 0, BodyRefId: 1);
        var el2 = new OrbitalElements(a, 0, 0, 0, 0, MeanAnomaly: System.Math.PI / 2, Epoch: 0, BodyRefId: 1);
        var rel = RelativePhase.RelativeState(mu, el1, el2, universalTime: 0);
        var chord = 2.0 * a * System.Math.Sin(System.Math.PI / 4); // 2 a sin(Δν/2)
        Assert.Equal(chord, rel.Position.Magnitude, precision: 3);
    }
}
