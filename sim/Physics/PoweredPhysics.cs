using Periapsis.Sim.Aero;
using Periapsis.Sim.Math;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Thermal;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Physics step with optional local-tank thruster and optional synthetic drag
/// (docs/09 §1.6 mass + rocket equation; §2.6 dimensional drag skeleton).
/// Propellant drain is forward-Euler; thrust acceleration uses mass at the start of the burn segment.
/// Mid-step empty: fire only for <c>t_fire = m_prop / ṁ</c>, then coast the remainder (split step).
/// Extra acceleration order: <c>a_extra = a_thrust + a_drag</c>. Drag is re-evaluated at each RK4 stage
/// via <see cref="PhysicsIntegrator.StepWithAero"/>. No atmosphere co-rotation.
/// </summary>
public static class PoweredPhysics
{
    /// <summary>
    /// One (or split) integration step. <paramref name="mu"/> may be 0 to disable gravity (vacuum free-space tests).
    /// When <paramref name="thruster"/> is null or <paramref name="firing"/> is false, pure coast (plus drag if aero set).
    /// <paramref name="throttle"/> scales mass flow and thrust in [0, 1] while firing; ignored when not firing.
    /// When <paramref name="thrustDirectionOverride"/> is set, it (normalized) replaces
    /// <see cref="SimpleThruster.ThrustDirection"/>.
    /// Third tuple element is <c>a_thrust + a_drag</c> evaluated at the start of the last motion segment
    /// (for handoff / coast checks).
    /// </summary>
    public static (PhysicsState State, ResourceInventory Inventory, Vec3 ExtraAcceleration)
        Step(
            PhysicsState state,
            ResourceInventory inventory,
            double mu,
            double deltaTime,
            SimpleThruster? thruster = null,
            bool firing = false,
            ExponentialAtmosphere? atmosphere = null,
            AeroProfile? aeroProfile = null,
            ResourceFlowMode flowMode = ResourceFlowMode.AllVessel,
            double throttle = 1.0,
            Vec3? thrustDirectionOverride = null)
    {
        Guard.ThrowIfNull(inventory);
        if (mu < 0)
            throw new ArgumentOutOfRangeException(nameof(mu), "μ must be ≥ 0 (0 disables gravity).");
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime));
        if (throttle < 0 || throttle > 1)
            throw new ArgumentOutOfRangeException(nameof(throttle), "Throttle must be in [0, 1].");
        ValidateAeroPair(atmosphere, aeroProfile);
        if (deltaTime == 0)
            return (state, inventory, Vec3.Zero);

        var applied = firing ? throttle : 0.0;
        if (thruster is null || applied == 0)
        {
            var mass = inventory.TotalMass;
            var aExtra = SampleExtra(state.Position, state.Velocity, mass, Vec3.Zero, atmosphere, aeroProfile);
            var coast = StepMotion(state, mu, deltaTime, mass, Vec3.Zero, atmosphere, aeroProfile);
            return (coast, inventory, aExtra);
        }

        return StepWithThruster(
            state, inventory, mu, deltaTime, thruster, atmosphere, aeroProfile, flowMode,
            applied, thrustDirectionOverride);
    }

    /// <summary>
    /// Coast (no thruster) with optional drag. Convenience for integration tests.
    /// </summary>
    public static PhysicsState StepCoast(
        PhysicsState state,
        double mu,
        double deltaTime,
        double mass,
        ExponentialAtmosphere? atmosphere = null,
        AeroProfile? aeroProfile = null)
    {
        if (mass <= 0)
            throw new ArgumentOutOfRangeException(nameof(mass));
        if (mu < 0)
            throw new ArgumentOutOfRangeException(nameof(mu), "μ must be ≥ 0 (0 disables gravity).");
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime));
        ValidateAeroPair(atmosphere, aeroProfile);
        if (deltaTime == 0)
            return state with { Mass = mass };
        return StepMotion(state, mu, deltaTime, mass, Vec3.Zero, atmosphere, aeroProfile);
    }

    /// <summary>
    /// Coast + synthetic thermal step. Motion uses start-of-step thermal rates (Euler).
    /// Overheat sets sticky fail; does not block physics or rails handoff.
    /// </summary>
    public static (PhysicsState State, ThermalState Thermal) StepCoastThermal(
        PhysicsState state,
        double mu,
        double deltaTime,
        double mass,
        ThermalState thermal,
        ThermalProfile thermalProfile,
        ExponentialAtmosphere? atmosphere = null,
        AeroProfile? aeroProfile = null,
        double convectiveCoefficient = ThermalModel.DefaultConvectiveCoefficient)
    {
        var thermalAfter = ThermalModel.Step(
            thermal,
            thermalProfile,
            state.Position,
            state.Velocity,
            atmosphere,
            aeroProfile,
            deltaTime,
            convectiveCoefficient);

        var phys = StepCoast(state, mu, deltaTime, mass, atmosphere, aeroProfile);
        return (phys, thermalAfter);
    }

    private static (PhysicsState, ResourceInventory, Vec3) StepWithThruster(
        PhysicsState state,
        ResourceInventory inventory,
        double mu,
        double deltaTime,
        SimpleThruster thruster,
        ExponentialAtmosphere? atmosphere,
        AeroProfile? aeroProfile,
        ResourceFlowMode flowMode,
        double throttle,
        Vec3? thrustDirectionOverride)
    {
        var tankIdx = inventory.IndexOf(thruster.PropellantName);
        if (tankIdx < 0)
            throw new InvalidOperationException($"No tank for propellant '{thruster.PropellantName}'.");

        // Density from first matching tank (multi-tank same resource assumes shared density).
        var density = inventory.Tanks[tankIdx].Definition.Density;
        if (density <= 0)
            throw new InvalidOperationException(
                $"Thruster propellant '{thruster.PropellantName}' has density ≤ 0; cannot convert mass flow to resource units.");

        // Drainable only (skips NoFlow tanks; respects vessel flowMode).
        var propMassAvailable = inventory.DrainablePropellantMass(thruster.PropellantName, flowMode);
        if (propMassAvailable <= 0)
        {
            var mass = inventory.TotalMass;
            var aEmpty = SampleExtra(state.Position, state.Velocity, mass, Vec3.Zero, atmosphere, aeroProfile);
            var coast = StepMotion(state, mu, deltaTime, mass, Vec3.Zero, atmosphere, aeroProfile);
            return (coast, inventory, aEmpty);
        }

        var mDot = thruster.PropellantMassFlowKgPerSec * throttle;
        var tFireMax = propMassAvailable / mDot;
        var tFire = System.Math.Min(deltaTime, tFireMax);

        var mass0 = inventory.TotalMass;
        var direction = thruster.ThrustDirection(state.RelativeState, thrustDirectionOverride);
        var aThrust = direction * (thruster.ThrustForceNewtons * throttle / mass0);
        var aBurn = SampleExtra(state.Position, state.Velocity, mass0, aThrust, atmosphere, aeroProfile);

        // Burn segment
        var afterBurn = StepMotion(state, mu, tFire, mass0, aThrust, atmosphere, aeroProfile);

        // Drain propellant mass → resource units under flowMode
        var propMassBurned = mDot * tFire;
        var unitsBurned = propMassBurned / density;
        var (invAfter, _) = inventory.Drain(thruster.PropellantName, unitsBurned, flowMode);

        afterBurn = afterBurn with { Mass = invAfter.TotalMass };

        if (tFire >= deltaTime)
            return (afterBurn, invAfter, aBurn);

        // Coast remainder after empty
        var coastDt = deltaTime - tFire;
        var aCoast = SampleExtra(
            afterBurn.Position, afterBurn.Velocity, invAfter.TotalMass, Vec3.Zero, atmosphere, aeroProfile);
        var afterCoast = StepMotion(
            afterBurn, mu, coastDt, invAfter.TotalMass, Vec3.Zero, atmosphere, aeroProfile);
        afterCoast = afterCoast with { Mass = invAfter.TotalMass };
        return (afterCoast, invAfter, aCoast);
    }

    /// <summary><c>a_thrust + a_drag</c> at a sample state (handoff / coast reporting).</summary>
    internal static Vec3 SampleExtra(
        Vec3 position,
        Vec3 velocity,
        double mass,
        Vec3 thrustAcceleration,
        ExponentialAtmosphere? atmosphere,
        AeroProfile? aeroProfile)
    {
        var a = thrustAcceleration;
        if (atmosphere is not null && aeroProfile is not null)
            a += DragForce.Acceleration(position, velocity, mass, atmosphere.Value, aeroProfile.Value);
        return a;
    }

    internal static void ValidateAeroPair(ExponentialAtmosphere? atmosphere, AeroProfile? aeroProfile)
    {
        if (atmosphere is null != aeroProfile is null)
            throw new ArgumentException("Atmosphere and aero profile must both be set or both null.");
    }

    private static PhysicsState StepMotion(
        PhysicsState state,
        double mu,
        double dt,
        double mass,
        Vec3 thrustAcceleration,
        ExponentialAtmosphere? atmosphere,
        AeroProfile? aeroProfile)
    {
        if (dt <= 0)
            return state with { Mass = mass };

        return PhysicsIntegrator.StepWithAero(
            state, mu, dt, mass, thrustAcceleration, atmosphere, aeroProfile);
    }
}
