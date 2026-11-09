// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1599: an orbit within 1e-10 of a parabola (an escape a manoeuvre node can leave a craft on) is a valid conic, not an exception.</summary>
public class NearParabolicTests
{
    private const double Mu = 3.5316e12;

    private static StateVector Escape(double speedFactor, double r = 7.0e5, double flightPathDeg = 0.0)
    {
        var speed = System.Math.Sqrt(2.0 * Mu / r) * speedFactor;
        var gamma = flightPathDeg * System.Math.PI / 180.0;
        return new StateVector(new Vec3(r, 0, 0), new Vec3(speed * System.Math.Sin(gamma), speed * System.Math.Cos(gamma), 0));
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.0 + 1e-11)]
    [InlineData(1.0 - 1e-11)]
    [InlineData(1.0 + 1e-9)]
    [InlineData(1.0 - 1e-9)]
    public void State_to_elements_to_state_returns_the_state(double speedFactor)
    {
        var s = Escape(speedFactor, flightPathDeg: 20.0);
        var el = TwoBody.ElementsFromState(Mu, s, 100.0);
        var back = TwoBody.StateFromElements(Mu, el, 100.0);
        Assert.True((back.Position - s.Position).Magnitude < 1e-6 * s.Position.Magnitude, "position");
        Assert.True((back.Velocity - s.Velocity).Magnitude < 1e-6 * s.Velocity.Magnitude, "velocity");
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.0 + 1e-11)]
    [InlineData(1.0 - 1e-11)]
    public void Propagation_conserves_angular_momentum_and_zero_energy(double speedFactor)
    {
        var s = Escape(speedFactor, flightPathDeg: 20.0);
        var el = TwoBody.ElementsFromState(Mu, s, 0.0);
        var h0 = Vec3.Cross(s.Position, s.Velocity).Magnitude;
        foreach (var dt in new[] { -3000.0, -100.0, 50.0, 4000.0, 90000.0 })
        {
            var t = TwoBody.StateFromElements(Mu, el, dt);
            var h = Vec3.Cross(t.Position, t.Velocity).Magnitude;
            Assert.Equal(h0, h, h0 * 1e-9);
            var energy = 0.5 * t.Velocity.SqrMagnitude - Mu / t.Position.Magnitude;
            Assert.True(System.Math.Abs(energy) < 1e-8 * Mu / t.Position.Magnitude, $"energy at {dt}");
        }
    }

    [Fact]
    public void Propagating_forward_then_back_through_new_elements_is_the_identity()
    {
        var s = Escape(1.0, flightPathDeg: -15.0);
        var el = TwoBody.ElementsFromState(Mu, s, 0.0);
        var later = TwoBody.StateFromElements(Mu, el, 1234.0);
        var el2 = TwoBody.ElementsFromState(Mu, later, 1234.0);
        var back = TwoBody.StateFromElements(Mu, el2, 0.0);
        Assert.True((back.Position - s.Position).Magnitude < 1e-6 * s.Position.Magnitude);
        Assert.True((back.Velocity - s.Velocity).Magnitude < 1e-6 * s.Velocity.Magnitude);
    }

    [Fact]
    public void Near_parabolic_elements_do_not_throw_in_the_state_function()
    {
        var el = new OrbitalElements(-1e15, 1.0 + 5e-11,0.1, 0.2, 0.3, 0.0, 0.0, 0);
        var s = TwoBody.StateFromElements(Mu, el, 10.0);
        Assert.False(double.IsNaN(s.Position.Magnitude));
    }
}
