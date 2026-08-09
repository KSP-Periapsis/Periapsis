using Periapsis.Sim.Math;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Physics step with optional local-tank thruster (docs/09 §1.6 mass + rocket equation).
/// Propellant drain is forward-Euler; thrust acceleration uses mass at the start of the burn segment.
/// Mid-step empty: fire only for <c>t_fire = m_prop / ṁ</c>, then coast the remainder (split step).
/// </summary>
public static class PoweredPhysics
{
    /// <summary>
    /// One (or split) integration step. <paramref name="mu"/> may be 0 to disable gravity (vacuum free-space tests).
    /// When <paramref name="thruster"/> is null or <paramref name="firing"/> is false, pure coast.
    /// </summary>
    public static (PhysicsState State, ResourceInventory Inventory, Vec3 ThrustAcceleration)
        Step(
            PhysicsState state,
            ResourceInventory inventory,
            double mu,
            double deltaTime,
            SimpleThruster? thruster = null,
            bool firing = false)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        if (mu < 0)
            throw new ArgumentOutOfRangeException(nameof(mu), "μ must be ≥ 0 (0 disables gravity).");
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime));
        if (deltaTime == 0)
            return (state, inventory, Vec3.Zero);

        if (thruster is null || !firing)
        {
            var coast = StepMotion(state, mu, deltaTime, Vec3.Zero, inventory.TotalMass);
            return (coast, inventory, Vec3.Zero);
        }

        return StepWithThruster(state, inventory, mu, deltaTime, thruster);
    }

    private static (PhysicsState, ResourceInventory, Vec3) StepWithThruster(
        PhysicsState state,
        ResourceInventory inventory,
        double mu,
        double deltaTime,
        SimpleThruster thruster)
    {
        var tankIdx = inventory.IndexOf(thruster.PropellantName);
        if (tankIdx < 0)
            throw new InvalidOperationException($"No tank for propellant '{thruster.PropellantName}'.");

        var tank = inventory.Tanks[tankIdx];
        if (tank.Definition.Density <= 0)
            throw new InvalidOperationException(
                $"Thruster propellant '{thruster.PropellantName}' has density ≤ 0; cannot convert mass flow to resource units.");

        var propMassAvailable = tank.ContentsMass;
        if (propMassAvailable <= 0 || tank.Amount <= 0)
        {
            var coast = StepMotion(state, mu, deltaTime, Vec3.Zero, inventory.TotalMass);
            return (coast, inventory, Vec3.Zero);
        }

        var mDot = thruster.PropellantMassFlowKgPerSec;
        var tFireMax = propMassAvailable / mDot;
        var tFire = System.Math.Min(deltaTime, tFireMax);

        var mass0 = inventory.TotalMass;
        var direction = thruster.ThrustDirection(state.RelativeState);
        var aThrust = direction * (thruster.ThrustForceNewtons / mass0);

        // Burn segment
        var afterBurn = StepMotion(state, mu, tFire, aThrust, mass0);

        // Drain propellant mass → resource units
        var propMassBurned = mDot * tFire;
        var unitsBurned = propMassBurned / tank.Definition.Density;
        var (invAfter, _) = inventory.Drain(thruster.PropellantName, unitsBurned);

        // Sync PhysicsState.Mass with inventory
        afterBurn = afterBurn with { Mass = invAfter.TotalMass };

        if (tFire >= deltaTime)
            return (afterBurn, invAfter, aThrust);

        // Coast remainder after empty
        var coastDt = deltaTime - tFire;
        var afterCoast = StepMotion(afterBurn, mu, coastDt, Vec3.Zero, invAfter.TotalMass);
        afterCoast = afterCoast with { Mass = invAfter.TotalMass };
        return (afterCoast, invAfter, aThrust);
    }

    private static PhysicsState StepMotion(
        PhysicsState state,
        double mu,
        double dt,
        Vec3 aExtra,
        double mass)
    {
        if (dt <= 0)
            return state with { Mass = mass };

        if (mu == 0)
        {
            // Free space: a = a_extra only (constant)
            var r = state.Position;
            var v = state.Velocity;
            // RK4 with constant acceleration
            var k1v = aExtra;
            var k1r = v;
            var k2v = aExtra;
            var k2r = v + k1v * (0.5 * dt);
            var k3v = aExtra;
            var k3r = v + k2v * (0.5 * dt);
            var k4v = aExtra;
            var k4r = v + k3v * dt;
            var rNew = r + (k1r + k2r * 2 + k3r * 2 + k4r) * (dt / 6.0);
            var vNew = v + (k1v + k2v * 2 + k3v * 2 + k4v) * (dt / 6.0);
            return state with
            {
                Position = rNew,
                Velocity = vNew,
                UniversalTime = state.UniversalTime + dt,
                Mass = mass,
            };
        }

        var stepped = PhysicsIntegrator.Step(state, mu, dt, aExtra);
        return stepped with { Mass = mass };
    }
}
