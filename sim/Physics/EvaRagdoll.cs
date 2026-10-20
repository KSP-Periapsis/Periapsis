// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Plan 442: the person outside goes limp when they hit something at speed, tumbles under gravity with no control, and stands up after lying still for a while.
/// The three numbers that decide it come from the install's person part (<c>stumbleThreshold</c> 3.5, <c>recoverThreshold</c> 0.6, <c>recoverTime</c> 3): read as the
/// impact speed above which they go limp (m/s), the speed under which they count as at rest (m/s) and the seconds at rest before they stand [P] (what each key means is a
/// reading; the numbers are the install's). The bounce, friction and spin below are our own tuning [H], in <see cref="Tuning"/>.
/// Pure; the session owns the frames. The death rule (<see cref="EvaMotion.CrashSpeedMetresPerSecond"/>) is checked before this and is unchanged.
/// </summary>
public static class EvaRagdoll
{
    /// <summary>The install's thresholds (see the class remarks).</summary>
    public readonly record struct Settings(double StumbleSpeed, double RestSpeed, double RecoverSeconds)
    {
        /// <summary>The install's values for the stock person part. [P]</summary>
        public static Settings Default => new(3.5, 0.6, 3.0);
    }

    /// <summary>Our own tuning of the tumble. [H]</summary>
    public static class Tuning
    {
        /// <summary>Fraction of the closing speed that bounces back off the ground.</summary>
        public const double Restitution = 0.25;

        /// <summary>Per second decay of the speed along the ground while touching it.</summary>
        public const double GroundFriction = 2.5;

        /// <summary>Per second decay of the spin while touching the ground.</summary>
        public const double GroundSpinDamping = 3.0;

        /// <summary>The spin a hit sets going, rad/s per m/s of speed along the ground (a rolling body), at least <see cref="MinSpin"/>.</summary>
        public const double SpinPerSpeed = 1.0 / EvaMotion.RadiusMetres * 0.5;

        /// <summary>The least spin a hit sets going, rad/s.</summary>
        public const double MinSpin = 2.0;
    }

    /// <summary>The limp state: whether they are limp, how long they have lain at rest, and the spin (rad/s, body-fixed axis-angle vector).</summary>
    public readonly record struct State(bool Limp, double RestSeconds, Vec3 Spin)
    {
        /// <summary>Standing under their own control.</summary>
        public static State Standing => new(false, 0, Vec3.Zero);
    }

    /// <summary>Whether a hit of <paramref name="closingSpeed"/> (m/s along the surface normal) throws a person who is not yet limp. Fatal speeds are the caller's: they never get here.</summary>
    public static bool Triggers(double closingSpeed, Settings settings) => closingSpeed > settings.StumbleSpeed;

    /// <summary>The state a hit starts: limp, not yet at rest, spinning about the axis that rolls them along <paramref name="velocity"/> over ground with outward <paramref name="up"/>.</summary>
    public static State Begin(Vec3 velocity, Vec3 up, Vec3 facing)
    {
        var u = up.Normalized;
        var along = velocity - u * Vec3.Dot(velocity, u);
        var speed = along.Magnitude;
        // Rolling forward turns about up x velocity; with no sideways motion they topple forward over their own facing.
        var axis = speed > 1e-6 ? Vec3.Cross(u, along).Normalized : Vec3.Cross(u, facing).Normalized;
        var rate = System.Math.Max(Tuning.MinSpin, speed * Tuning.SpinPerSpeed);
        return new State(true, 0, axis * rate);
    }

    /// <summary>One limp step's result.</summary>
    public readonly record struct Step(Vec3 Position, Vec3 Velocity, Quat Attitude, State State, bool Touching, bool Recovered);

    /// <summary>
    /// Advances a limp person by <paramref name="deltaTime"/> in the body-fixed frame: gravity, a bounce and friction against the ground (<paramref name="hitPoint"/> and
    /// <paramref name="hitNormal"/>, or null with none in reach), the spin turning the attitude. Lying at rest (touching, slower than the settings' rest speed) for the recover time
    /// ends it: <see cref="Step.Recovered"/> is set and the state is standing. No input is read.
    /// </summary>
    public static Step Advance(State state, Vec3 position, Vec3 velocity, Quat attitude, Vec3 gravity, Vec3? hitPoint, Vec3? hitNormal, double deltaTime, Settings settings)
    {
        velocity += gravity * deltaTime;
        var moved = position + velocity * deltaTime;
        var spin = state.Spin;
        var touching = false;
        if (hitPoint is { } p && hitNormal is { } nRaw)
        {
            var n = nRaw.Normalized;
            var height = Vec3.Dot(moved - p, n);
            if (height <= EvaMotion.RadiusMetres + 1e-6)
            {
                touching = true;
                moved += n * (EvaMotion.RadiusMetres - height);
                var vn = Vec3.Dot(velocity, n);
                if (vn < 0)
                    velocity -= n * vn * (1.0 + Tuning.Restitution);
                var tangent = velocity - n * Vec3.Dot(velocity, n);
                velocity = (velocity - tangent) + tangent * System.Math.Exp(-Tuning.GroundFriction * deltaTime);
                spin *= System.Math.Exp(-Tuning.GroundSpinDamping * deltaTime);
            }
        }

        var rate = spin.Magnitude;
        if (rate > 1e-9)
            attitude = (Quat.FromAxisAngle(spin / rate, rate * deltaTime) * attitude).Normalized;

        var atRest = touching && velocity.Magnitude < settings.RestSpeed;
        var rest = atRest ? state.RestSeconds + deltaTime : 0.0;
        if (rest >= settings.RecoverSeconds)
            return new Step(moved, velocity, attitude, State.Standing, touching, true);
        return new Step(moved, velocity, attitude, new State(true, rest, spin), touching, false);
    }
}
