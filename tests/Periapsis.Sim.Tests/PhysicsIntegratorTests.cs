// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

public class PhysicsIntegratorTests
{
    private const double Mu = 1e14;

    [Fact]
    public void Circular_orbit_radius_stable_over_several_periods()
    {
        const double a = 2e7;
        var el = new OrbitalElements(a, 0, 0, 0, 0, 0, 0, 1);
        var rails = new RailsVessel(1, el, 0);
        var state = PhysicsState.FromRails(rails, Mu);
        var T = TwoBody.Period(Mu, a);
        // ~200 steps per period, 3 periods
        var dt = T / 200.0;
        var end = 3.0 * T;
        var t = 0.0;
        while (t < end)
        {
            var step = System.Math.Min(dt, end - t);
            state = PhysicsIntegrator.Step(state, Mu, step);
            t += step;
        }

        // Documented tolerance: relative radius error after 3 periods with dt = T/200
        const double relTol = 5e-4;
        var err = System.Math.Abs(state.Position.Magnitude - a) / a;
        Assert.True(err < relTol, $"radius drift {err:E4} (limit {relTol}); |r|={state.Position.Magnitude}");
    }

    [Fact]
    public void Short_coast_agrees_with_rails_modestly()
    {
        const double a = 2e7;
        var el = new OrbitalElements(a, 0.02, 0.1, 0.2, 0.3, 0.4, 0, 1);
        var rails0 = new RailsVessel(1, el, 0);
        var T = TwoBody.Period(Mu, a);
        var coast = T / 20.0;

        var rails1 = RailsPropagator.Propagate(
            rails0,
            new[] { new Bodies.BodyRecord(1, Mu, 1e12, null) },
            new Dictionary<int, Vec3> { [1] = Vec3.Zero },
            coast,
            maxStep: coast);

        var phys = PhysicsState.FromRails(rails0, Mu);
        var dt = coast / 50.0;
        var t = 0.0;
        while (t < coast)
        {
            var step = System.Math.Min(dt, coast - t);
            phys = PhysicsIntegrator.Step(phys, Mu, step);
            t += step;
        }

        var rRails = rails1.RelativeState(Mu).Position;
        // Physics drifts more than rails; relative error < 1e-3 over T/20 with 50 substeps
        const double relTol = 1e-3;
        var err = (phys.Position - rRails).Magnitude / System.Math.Max(rRails.Magnitude, 1.0);
        Assert.True(err < relTol, $"physics vs rails relative error {err:E4} (limit {relTol})");
    }

    [Fact]
    public void Constant_thrust_increases_energy()
    {
        const double a = 2e7;
        var el = new OrbitalElements(a, 0, 0, 0, 0, 0, 0, 1);
        var state = PhysicsState.FromRails(new RailsVessel(1, el, 0), Mu);
        var e0 = TwoBody.SpecificEnergy(Mu, a);

        // Small prograde-ish thrust along +Y while at +X peri of circular
        var aThrust = new Vec3(0, 0.5, 0); // m/s² constant
        for (var i = 0; i < 100; i++)
            state = PhysicsIntegrator.Step(state, Mu, 1.0, aThrust);

        var energy = 0.5 * state.Velocity.SqrMagnitude - Mu / state.Position.Magnitude;
        Assert.True(energy > e0, $"energy should rise under thrust: e0={e0}, e={energy}");
    }
}
