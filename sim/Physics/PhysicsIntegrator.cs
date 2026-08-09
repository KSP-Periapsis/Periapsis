using Periapsis.Sim.Aero;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Fixed-step RK4 integration of point-mass two-body gravity plus optional accelerations
/// (docs/09 §2.2): <c>a_g = −μ r / |r|³</c>, plus thrust and/or drag.
/// </summary>
public static class PhysicsIntegrator
{
    /// <summary>
    /// One RK4 step with constant extra acceleration (legacy / simple callers).
    /// </summary>
    public static PhysicsState Step(
        PhysicsState state,
        double mu,
        double deltaTime,
        Vec3? extraAcceleration = null)
    {
        var aExtra = extraAcceleration ?? Vec3.Zero;
        return Step(state, mu, deltaTime, (r, v) => aExtra);
    }

    /// <summary>
    /// One RK4 step. <paramref name="extraAcceleration"/> may depend on (r, v) — e.g. drag.
    /// Total <c>a = a_g(r) + a_extra(r,v)</c>. <paramref name="mu"/> may be 0 (no gravity).
    /// </summary>
    public static PhysicsState Step(
        PhysicsState state,
        double mu,
        double deltaTime,
        Func<Vec3, Vec3, Vec3> extraAcceleration)
    {
        ArgumentNullException.ThrowIfNull(extraAcceleration);
        if (mu < 0)
            throw new ArgumentOutOfRangeException(nameof(mu), "μ must be ≥ 0 (0 disables gravity).");
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime), "Δt must be ≥ 0.");
        if (deltaTime == 0)
            return state;

        var r = state.Position;
        var v = state.Velocity;
        var dt = deltaTime;

        Vec3 Accel(Vec3 rr, Vec3 vv) => Acceleration(mu, rr, extraAcceleration(rr, vv));

        var k1v = Accel(r, v);
        var k1r = v;

        var r2 = r + k1r * (0.5 * dt);
        var v2 = v + k1v * (0.5 * dt);
        var k2v = Accel(r2, v2);
        var k2r = v2;

        var r3 = r + k2r * (0.5 * dt);
        var v3 = v + k2v * (0.5 * dt);
        var k3v = Accel(r3, v3);
        var k3r = v3;

        var r4 = r + k3r * dt;
        var v4 = v + k3v * dt;
        var k4v = Accel(r4, v4);
        var k4r = v4;

        var rNew = r + (k1r + k2r * 2.0 + k3r * 2.0 + k4r) * (dt / 6.0);
        var vNew = v + (k1v + k2v * 2.0 + k3v * 2.0 + k4v) * (dt / 6.0);

        return state with
        {
            Position = rNew,
            Velocity = vNew,
            UniversalTime = state.UniversalTime + dt,
        };
    }

    /// <summary>
    /// Convenience: gravity + constant thrust + optional drag (drag evaluated at each RK4 stage).
    /// </summary>
    public static PhysicsState StepWithAero(
        PhysicsState state,
        double mu,
        double deltaTime,
        double mass,
        Vec3 thrustAcceleration,
        ExponentialAtmosphere? atmosphere = null,
        AeroProfile? aeroProfile = null)
    {
        if (mass <= 0)
            throw new ArgumentOutOfRangeException(nameof(mass));

        return Step(state, mu, deltaTime, (r, v) =>
        {
            var a = thrustAcceleration;
            if (atmosphere is ExponentialAtmosphere atm && aeroProfile is AeroProfile profile)
                a += DragForce.Acceleration(r, v, mass, atm, profile);
            return a;
        }) with { Mass = mass };
    }

    /// <summary>Two-body gravity + extra. Gravity omitted when μ = 0.</summary>
    public static Vec3 Acceleration(double mu, Vec3 position, Vec3 extraAcceleration)
    {
        if (mu == 0)
            return extraAcceleration;

        var r2 = position.SqrMagnitude;
        if (r2 == 0)
            throw new ArgumentException("Position at attractor centre; gravity undefined.", nameof(position));
        var r = System.Math.Sqrt(r2);
        var invR3 = 1.0 / (r2 * r);
        return position * (-mu * invR3) + extraAcceleration;
    }
}
