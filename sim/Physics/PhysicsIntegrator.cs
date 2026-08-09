using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Fixed-step RK4 integration of point-mass two-body gravity plus optional extra acceleration
/// (docs/09 §2.2): <c>a_g = −μ r / |r|³</c>, <c>a = a_g + a_extra</c>.
/// </summary>
public static class PhysicsIntegrator
{
    /// <summary>
    /// One RK4 step. <paramref name="extraAcceleration"/> is constant over the step (inertial/parent frame
    /// same basis as relative r,v when the attractor is at rest).
    /// </summary>
    public static PhysicsState Step(
        PhysicsState state,
        double mu,
        double deltaTime,
        Vec3? extraAcceleration = null)
    {
        if (mu < 0)
            throw new ArgumentOutOfRangeException(nameof(mu), "μ must be ≥ 0 (0 disables gravity).");
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime), "Δt must be ≥ 0.");
        if (deltaTime == 0)
            return state;

        var aExtra = extraAcceleration ?? Vec3.Zero;
        var r = state.Position;
        var v = state.Velocity;
        var dt = deltaTime;

        // RK4: y = (r, v), y' = (v, a(r))
        var k1v = Acceleration(mu, r, aExtra);
        var k1r = v;

        var r2 = r + k1r * (0.5 * dt);
        var v2 = v + k1v * (0.5 * dt);
        var k2v = Acceleration(mu, r2, aExtra);
        var k2r = v2;

        var r3 = r + k2r * (0.5 * dt);
        var v3 = v + k2v * (0.5 * dt);
        var k3v = Acceleration(mu, r3, aExtra);
        var k3r = v3;

        var r4 = r + k3r * dt;
        var v4 = v + k3v * dt;
        var k4v = Acceleration(mu, r4, aExtra);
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

    /// <summary>Two-body gravity + extra: <c>−μ r/|r|³ + a_extra</c>. Gravity omitted when μ = 0.</summary>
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
