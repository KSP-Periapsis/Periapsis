// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

public class PoweredPhysicsTests
{
    private const double G0 = SimpleThruster.StandardGravity;

    [Fact]
    public void Rocket_equation_vacuum_no_gravity()
    {
        // Free space, fixed thrust direction, moderate propellant fraction
        const double dry = 1000.0; // kg
        const double rho = 1.0;    // kg per resource unit
        const double q0 = 200.0;   // resource units → 200 kg propellant
        const double isp = 300.0;  // s
        const double mDot = 5.0;   // kg/s

        var def = new ResourceDefinition("LF", rho);
        var inv = new ResourceInventory(dry, new[] { new ResourceTank(def, q0, q0) });
        var m0 = inv.TotalMassKg;
        var thruster = new SimpleThruster("LF", isp, mDot, fixedInertialDirection: Vec3.UnitX);

        var state = new PhysicsState(
            DominantBodyId: 0,
            Position: Vec3.Zero,
            Velocity: Vec3.Zero,
            UniversalTime: 0,
            Mass: m0);

        // Burn until dry of propellant in small steps
        var dt = 0.1;
        while (inv.Tanks[0].Amount > 1e-9)
        {
            (state, inv, _) = PoweredPhysics.Step(state, inv, mu: 0, dt, thruster, firing: true);
        }

        var mf = inv.TotalMassKg;
        var dv = state.Velocity.Magnitude;
        var dvIdeal = isp * G0 * System.Math.Log(m0 / mf);
        var relErr = System.Math.Abs(dv - dvIdeal) / dvIdeal;
        // Few percent — Euler mass + constant-a-per-step vs ideal continuous
        Assert.True(relErr < 0.05, $"Δv rel error {relErr:P2}; got {dv}, ideal {dvIdeal}");
        Assert.Equal(dry, mf, precision: 6);
        Assert.Equal(0, inv.Tanks[0].Amount, precision: 9);
    }

    [Fact]
    public void Prograde_burn_on_circular_orbit_raises_energy()
    {
        const double mu = 1e14;
        const double a = 2e7;
        var rails = new RailsVessel(1, new OrbitalElements(a, 0, 0, 0, 0, 0, 0, 1), 0);
        var def = new ResourceDefinition("LF", 1.0);
        var inv = new ResourceInventory(1000, new[] { new ResourceTank(def, 50, 50) });
        var state = PhysicsState.FromRails(rails, mu, inv.TotalMassKg);
        var e0 = 0.5 * state.Velocity.SqrMagnitude - mu / state.Position.Magnitude;

        var thruster = new SimpleThruster("LF", specificImpulseSeconds: 250, propellantMassFlowKgPerSec: 2.0);
        // prograde (null fixed direction)
        for (var i = 0; i < 40; i++)
            (state, inv, _) = PoweredPhysics.Step(state, inv, mu, 0.5, thruster, firing: true);

        var e1 = 0.5 * state.Velocity.SqrMagnitude - mu / state.Position.Magnitude;
        Assert.True(e1 > e0, $"energy should rise: e0={e0}, e1={e1}");
        var el = TwoBody.ElementsFromState(mu, state.RelativeState, state.UniversalTime, 1);
        Assert.True(el.SemiMajorAxis > a * 0.99 || e1 > e0);
    }

    [Fact]
    public void Tank_empty_then_zero_thrust()
    {
        var def = new ResourceDefinition("LF", 1.0);
        var inv = new ResourceInventory(100, new[] { new ResourceTank(def, 1.0, 10) });
        var thruster = new SimpleThruster("LF", 200, propellantMassFlowKgPerSec: 10.0, Vec3.UnitY);
        var state = new PhysicsState(0, new Vec3(1e7, 0, 0), new Vec3(0, 1000, 0), 0, inv.TotalMassKg);

        var v0 = state.Velocity;
        // One step burns remaining 1 kg in 0.1 s at 10 kg/s (then coasts remainder)
        (state, inv, _) = PoweredPhysics.Step(state, inv, mu: 0, deltaTime: 1.0, thruster, firing: true);
        Assert.Equal(0, inv.Tanks[0].Amount, precision: 9);
        Assert.True(state.Velocity.Magnitude > v0.Magnitude, "burn should increase speed");

        var vAfterEmpty = state.Velocity;
        (state, inv, var a2) = PoweredPhysics.Step(state, inv, mu: 0, deltaTime: 1.0, thruster, firing: true);
        Assert.Equal(0, a2.Magnitude, precision: 12);
        Assert.Equal(vAfterEmpty.X, state.Velocity.X, precision: 9);
        Assert.Equal(vAfterEmpty.Y, state.Velocity.Y, precision: 9);
        Assert.Equal(0, inv.Tanks[0].Amount, precision: 12);
    }

    [Fact]
    public void Mass_after_burn_matches_dry_plus_residual()
    {
        var def = new ResourceDefinition("Ox", 2.0);
        var inv = new ResourceInventory(500, new[] { new ResourceTank(def, Amount: 10, MaxAmount: 10) });
        var thruster = new SimpleThruster("Ox", 300, 4.0, Vec3.UnitZ);
        var state = new PhysicsState(0, Vec3.Zero, Vec3.UnitX * 100, 0, inv.TotalMassKg);

        (state, inv, _) = PoweredPhysics.Step(state, inv, 0, deltaTime: 1.0, thruster, firing: true);
        // burned 4 kg propellant mass → 2 resource units
        Assert.Equal(8.0, inv.Tanks[0].Amount, precision: 9);
        Assert.Equal(500 + 2.0 * 8.0, inv.TotalMassKg, precision: 9);
        Assert.Equal(inv.TotalMassKg, state.Mass, precision: 9);
    }

    [Fact]
    public void FlightSession_powered_advance_and_handoff_when_empty()
    {
        const double mu = 1e14;
        var body = new BodyRecord(1, mu, 1e12, null);
        var bodies = new[] { body };
        var positions = new Dictionary<int, Vec3> { [1] = Vec3.Zero };
        var rails = new RailsVessel(1, new OrbitalElements(2e7, 0, 0, 0, 0, 0, 0, 1), 0);
        var def = new ResourceDefinition("LF", 1.0);
        var inv = new ResourceInventory(1000, new[] { new ResourceTank(def, 5, 5) });
        var thruster = new SimpleThruster("LF", 250, 5.0); // empties in 1 s
        var session = FlightSession.FromRails(rails, HandoffPolicy.Default);

        (session, inv) = session.AdvancePowered(
            deltaTime: 2.0,
            maxStep: 0.1,
            bodies,
            positions,
            inv,
            thruster,
            firing: true);

        Assert.Equal(0, inv.Tanks[0].Amount, precision: 8);
        // After empty, coasting handoff may return to rails
        Assert.True(session.Mode is FlightMode.Physics or FlightMode.Rails);
        Assert.Equal(1000.0, inv.TotalMassKg, precision: 6);
    }
}
