// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Robotics;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Robotics;

/// <summary>
/// plan 458 (robotics step 6): every number of the rotor model that the install does not state, in one place. The install gives the rotors' limits and the data of <see cref="RoboticServoSpec"/> (<c>[C]</c>); what
/// the units of those mean and how a rotor behaves is <c>[H]</c> until an owner observation (roadmap section 7, items 4 and 5), and each such rule is one constant here so an observation changes one line.
/// </summary>
public static class RotorConstants
{
    /// <summary><c>[H]</c> The blade pitch a rotor starts with, as a share of the blades' control range. The install gives no default and a blade at zero pitch makes no lift in still air; half the range lifts (heli blades 7.5 degrees, propellers 30).</summary>
    public const double DefaultPitch = 0.5;

    /// <summary><c>[H]</c> <c>maxMotorOutput</c> is in kN m (the unit step 5 reads it in), so N m is this times the config's value.</summary>
    public const double MotorTorqueScale = 1000.0;

    /// <summary><c>[H]</c> <c>brakeTorque</c> is in kN m too.</summary>
    public const double BrakeTorqueScale = 1000.0;

    /// <summary><c>[H]</c> <c>rotorSpoolTime = 150</c> read as the largest rate the commanded speed may rise at, in rpm per second (a time of 150 seconds is not credible for a motor): 460 rpm in about 3 seconds.</summary>
    public const double SpoolRpmPerSecondPerUnit = 1.0;

    /// <summary><c>[H]</c> The time constant the motor closes the gap to the commanded speed in (the drive follows it as a first-order lag, in closed form, so the step size never matters).</summary>
    public const double MotorResponseSeconds = 0.1;

    /// <summary><c>[H]</c> The spinning hub's radius for its own inertia, <c>1/2 m r^2</c> of the rotor part's mass: so a rotor with no blades still has a spin inertia.</summary>
    public const double HubRadiusMetres = 0.25;

    /// <summary><c>[H]</c> The share of the full-rate charge draw a spinning motor takes at no load; at full torque it takes the whole rate (the load term of the step doc).</summary>
    public const double IdleDrawShare = 0.5;

    /// <summary><c>[H]</c> A rotor engine's alternator works from this share of the rpm limit up.</summary>
    public const double AlternatorSpinShare = 0.05;

    /// <summary><c>[H]</c> Pitch actuator speed used when the blade gives none, 1/s: the share of the gap closed per second, as the steering surfaces' actuator is read (plan 355).</summary>
    public const double DefaultPitchActuatorPerSecond = 30.0;

    /// <summary><c>[H]</c> One increment action moves a rotor's rpm target by this share of its rpm limit when the player has set no step.</summary>
    public const double DefaultTargetStepShare = 1.0 / 12.0;

    /// <summary>
    /// <c>[H]</c> The spinning rotor's gyroscopic effect on the craft (a turning base turns the rotor's momentum with it). Off: the measurement the step doc asks for (<c>H T / I</c>, the rotor's angular momentum times the
    /// control law's response time over the craft's inertia, on the 18 stock rotors at 460 rpm) is 0.00 to 0.01 against the 0.10 it puts the threshold at; the blades are point masses at their mass points (the convention of
    /// the vessel's own inertia), 0.1 to 1.5 m out. A session can turn it on (<c>DemoFreePlaySession.RotorGyroscopic</c>).
    /// </summary>
    public const bool Gyroscopic = false;

    /// <summary>rpm to rad/s.</summary>
    public const double RpmToRadPerSecond = System.Math.PI / 30.0;

    /// <summary>A spin under this (rad/s) is at rest for the rotor's bookkeeping.</summary>
    public const double RestOmega = 1e-9;
}

/// <summary>A rotor's drive for a step (plan 458): the config's limits in SI with the player's settings applied.</summary>
/// <param name="MaxTorque">The motor's largest torque, N m (the config's <c>maxMotorOutput</c> times the player's torque share).</param>
/// <param name="FullTorque">The motor's torque at full share, N m (the denominator of the output fraction).</param>
/// <param name="BrakeTorque">The brake's torque, N m.</param>
/// <param name="LimitOmega">The rpm limit, rad/s.</param>
/// <param name="SpoolAcceleration">The fastest the commanded speed rises, rad/s^2.</param>
/// <param name="MatchBand">Within this of the target speed (rad/s) the rotor takes the target (<c>rotationMatch</c> of the limit, <c>[H]</c>).</param>
public readonly record struct RotorDrive(double MaxTorque, double FullTorque, double BrakeTorque, double LimitOmega, double SpoolAcceleration, double MatchBand);

/// <summary>What one step of a rotor did.</summary>
/// <param name="Omega">The spin after the step, rad/s.</param>
/// <param name="Angle">The spin angle after the step, rad in [0, 2 pi).</param>
/// <param name="MotorTorque">The torque the motor put on the rotor, N m (signed along the spin).</param>
/// <param name="BrakeTorque">The torque the brake took, N m (signed against the spin).</param>
/// <param name="AeroTorque">The blades' torque about the axis the step used, N m (negative: they resist).</param>
/// <param name="OutputFraction">The motor's output as a share of its full torque, 0 to 1.</param>
public readonly record struct RotorStepResult(double Omega, double Angle, double MotorTorque, double BrakeTorque, double AeroTorque, double OutputFraction);

/// <summary>
/// The spin of a rotor, pure (plan 458, robotics step 6). The rate equation <c>I dw/dt = tau_motor - tau_brake + tau_aero</c>: the motor is a speed servo that closes the gap to the commanded speed with a first-order lag
/// (time constant <see cref="RotorConstants.MotorResponseSeconds"/>) and a limited acceleration (<c>rotorSpoolTime</c>), its torque clamped to <c>maxMotorOutput</c> times the player's share and holding the speed against the blades' drag
/// (feed-forward); the brake is dry friction that stops a rotor and never reverses it; the blades' torque about the axis is linearised about the current spin and taken implicitly, so a big step is as stable as a small one.
/// No state outside the arguments: the same input gives the same bits.
/// </summary>
public static class RotorDynamics
{
    /// <summary>The drive of <paramref name="spec"/> with the player's <paramref name="settings"/>.</summary>
    public static RotorDrive DriveOf(RoboticServoSpec spec, RoboticSettings settings)
    {
        Guard.ThrowIfNull(spec);
        Guard.ThrowIfNull(settings);
        var full = spec.MaxMotorOutput * RotorConstants.MotorTorqueScale;
        var share = System.Math.Clamp(settings.TorqueLimit ?? 1.0, 0.0, 1.0);
        var limitRpm = spec.RpmLimit ?? spec.TraverseMax;
        var limit = limitRpm * RotorConstants.RpmToRadPerSecond;
        return new RotorDrive(
            full * share,
            full,
            (spec.BrakeTorque ?? 0.0) * RotorConstants.BrakeTorqueScale,
            limit,
            (spec.RotorSpoolTime ?? 0.0) * RotorConstants.SpoolRpmPerSecondPerUnit * RotorConstants.RpmToRadPerSecond,
            (spec.RotationMatch ?? 0.0) * limit);
    }

    /// <summary>The spin the rotor is asked for, rad/s: the target rpm (kept inside the limit), reversed when the direction is.</summary>
    public static double TargetOmega(RoboticServoSpec spec, RoboticSettings settings)
    {
        var limit = spec.RpmLimit ?? spec.TraverseMax;
        var rpm = System.Math.Clamp(settings.Target ?? 0.0, 0.0, limit);
        return (settings.Inverted ? -rpm : rpm) * RotorConstants.RpmToRadPerSecond;
    }

    /// <summary>The settings after one increment (<paramref name="direction"/> +1) or decrement (-1) of the rpm target, kept between 0 and the limit.</summary>
    public static RoboticSettings Nudge(RoboticServoSpec spec, RoboticSettings settings, int direction)
    {
        var limit = spec.RpmLimit ?? spec.TraverseMax;
        var step = settings.Increment is { } own && own > 0 ? own : limit * RotorConstants.DefaultTargetStepShare;
        var target = System.Math.Clamp((settings.Target ?? 0.0) + System.Math.Sign(direction) * step, 0.0, limit);
        return settings with { Target = target };
    }

    /// <summary>The pitch the player commands, -1 to 1.</summary>
    public static double CommandedPitch(RoboticSettings settings) => System.Math.Clamp(settings.Pitch ?? RotorConstants.DefaultPitch, -1.0, 1.0);

    /// <summary>The settings after the pitch moved by <paramref name="delta"/> (a share of the control range), kept inside -1 to 1.</summary>
    public static RoboticSettings NudgePitch(RoboticSettings settings, double delta) =>
        settings with { Pitch = System.Math.Clamp(CommandedPitch(settings) + delta, -1.0, 1.0) };

    /// <summary>Where the blades' pitch has got to after <paramref name="seconds"/>: a first-order lag toward the commanded pitch at <paramref name="actuatorPerSecond"/> (the share of the gap closed per second as an exponential rate).</summary>
    public static double StepPitch(double current, double commanded, double actuatorPerSecond, double seconds) =>
        current + (commanded - current) * (1.0 - System.Math.Exp(-System.Math.Max(actuatorPerSecond, 0.0) * System.Math.Max(seconds, 0.0)));

    /// <summary>
    /// One physics step. <paramref name="aeroTorque"/> is the blades' torque about the axis at the current spin (the sampler's reading, negative while they resist); the drag it stands for is taken as <c>c w |w|</c> and
    /// handled implicitly. <paramref name="supply"/> (0 to 1) scales the motor's torque limit (a rotor engine short of fuel or air). <paramref name="motorActive"/> false (motor off, no power, no supply) coasts under the
    /// blades' drag; <paramref name="brakeOn"/> brakes.
    /// </summary>
    public static RotorStepResult Step(double omega, double angle, double inertia, RotorDrive drive, double targetOmega, bool motorActive, bool brakeOn, double aeroTorque, double supply, double dt)
    {
        if (dt <= 0 || inertia <= 0)
            return new RotorStepResult(omega, angle, 0.0, 0.0, aeroTorque, 0.0);

        // The blades' drag, linearised about the current spin: tau(w') = tau0 - D (w' - w) with D = -dtau/dw = 2 c |w| = -2 tau0 / w for the drag c w |w| (never negative).
        var tau0 = aeroTorque;
        var damping = System.Math.Abs(omega) > RotorConstants.RestOmega ? System.Math.Max(0.0, -2.0 * tau0 / omega) : 0.0;

        var motor = 0.0;
        var saturated = false;
        var gap = targetOmega - omega;
        var inBand = System.Math.Abs(gap) <= drive.MatchBand;
        if (motorActive && !brakeOn)
        {
            var wanted = inBand ? gap : gap * (1.0 - System.Math.Exp(-dt / RotorConstants.MotorResponseSeconds));
            if (drive.SpoolAcceleration > 0.0)
                wanted = System.Math.Clamp(wanted, -drive.SpoolAcceleration * dt, drive.SpoolAcceleration * dt);
            // The torque that brings the spin to the desired one over the step against the drag, within what the motor can give.
            var required = inertia * wanted / dt - tau0;
            var limit = drive.MaxTorque * System.Math.Clamp(supply, 0.0, 1.0);
            motor = System.Math.Clamp(required, -limit, limit);
            saturated = System.Math.Abs(required) > limit;
        }

        var brake = 0.0;
        if (brakeOn)
            brake = drive.BrakeTorque * (omega > 0.0 ? 1.0 : omega < 0.0 ? -1.0 : 0.0);

        // Implicit in the drag: w' = (w + dt/I (motor - brake + tau0 + D w)) / (1 + dt D / I).
        var next = (omega + dt / inertia * (motor - brake + tau0 + damping * omega)) / (1.0 + dt * damping / inertia);
        var brakeApplied = 0.0;
        if (brakeOn)
        {
            // A brake only stops: it never reverses the rotor, and a held brake holds a rotor at rest.
            if (omega * next <= 0.0 || System.Math.Abs(omega) < RotorConstants.RestOmega)
                next = 0.0;
            // The torque the brake really gave: what the change of spin needed besides the drag (at most the brake's own).
            var needed = -(inertia * (next - omega) / dt - (tau0 - damping * (next - omega)));
            brakeApplied = System.Math.Min(drive.BrakeTorque, System.Math.Max(0.0, needed * (omega >= 0.0 ? 1.0 : -1.0))) * (omega >= 0.0 ? 1.0 : -1.0);
        }
        // Reaching the target inside the band takes it exactly (no creeping around it), unless the motor was at its limit.
        else if (motorActive && inBand && !saturated && System.Math.Abs(targetOmega - next) <= drive.MatchBand)
        {
            next = targetOmega;
        }

        var turn = angle + 0.5 * (omega + next) * dt;
        var wrapped = turn - System.Math.Floor(turn / (2.0 * System.Math.PI)) * 2.0 * System.Math.PI;
        return new RotorStepResult(next, wrapped, motor, brakeApplied, tau0, drive.FullTorque > 0 ? System.Math.Min(1.0, System.Math.Abs(motor) / drive.FullTorque) : 0.0);
    }

    /// <summary>
    /// The rotor's kinematic step (rails, <c>!TimeWarp.AllowsPhysics</c>): no air is sampled, so the spin goes to the target at the spool acceleration, or to rest at the same acceleration when the motor cannot run
    /// (off, no power, no supply, brake). Returns the spin and the angle.
    /// </summary>
    public static (double Omega, double Angle) StepOnRails(double omega, double angle, RotorDrive drive, double targetOmega, bool motorActive, bool brakeOn, double seconds)
    {
        if (seconds <= 0)
            return (omega, angle);
        var goal = motorActive && !brakeOn ? targetOmega : 0.0;
        var step = drive.SpoolAcceleration > 0 ? drive.SpoolAcceleration * seconds : System.Math.Abs(goal - omega);
        var next = System.Math.Abs(goal - omega) <= step ? goal : omega + System.Math.Sign(goal - omega) * step;
        var turn = angle + 0.5 * (omega + next) * seconds;
        return (next, turn - System.Math.Floor(turn / (2.0 * System.Math.PI)) * 2.0 * System.Math.PI);
    }

    /// <summary>plan 463: a running rotor engine on rails keeps its spin: the angle advances at the held spin for <paramref name="seconds"/>.</summary>
    public static (double Omega, double Angle) HoldOnRails(double omega, double angle, double seconds)
    {
        if (seconds <= 0)
            return (omega, angle);
        var turn = angle + omega * seconds;
        return (omega, turn - System.Math.Floor(turn / (2.0 * System.Math.PI)) * 2.0 * System.Math.PI);
    }

    /// <summary>The charge a motor draws per second at <paramref name="omega"/> with the motor's output at <paramref name="outputFraction"/>: the servos' formula at the rpm, between <see cref="RotorConstants.IdleDrawShare"/> of it at no load and all of it at full torque. Zero for a motor that is not running or a rotor engine (its spec has no charge row).</summary>
    public static double ElectricChargeRate(RoboticServoSpec spec, double omega, double outputFraction, bool motorActive)
    {
        if (!motorActive || System.Math.Abs(omega) < RotorConstants.RestOmega)
            return 0.0;
        var rpm = System.Math.Abs(omega) / RotorConstants.RpmToRadPerSecond;
        var load = RotorConstants.IdleDrawShare + (1.0 - RotorConstants.IdleDrawShare) * System.Math.Clamp(outputFraction, 0.0, 1.0);
        return spec.ElectricChargeRate(rpm) * load;
    }

    /// <summary>The rate of the resource <paramref name="name"/> a rotor engine takes at full output (units per second, <c>[H]</c>), or 0 when the spec has no such row (a plain rotor).</summary>
    public static double EngineRate(RoboticServoSpec spec, string name)
    {
        foreach (var r in spec.Resources)
        {
            if (r.NodeName != "OUTPUT_RESOURCE" && string.Equals(r.Name, name, StringComparison.Ordinal))
                return r.Rate;
        }
        return 0.0;
    }

    /// <summary>True for a rotor engine: a rotor whose module has a fuel row and an intake-air row (no <c>ModuleEngines</c>).</summary>
    public static bool IsEngine(RoboticServoSpec spec) => EngineRate(spec, "LiquidFuel") > 0.0 && EngineRate(spec, "IntakeAir") > 0.0;

    /// <summary>True while the rotor engine's alternator works: the rotor spins above its threshold (<see cref="RotorConstants.AlternatorSpinShare"/> of the limit).</summary>
    public static bool AlternatorRuns(RotorDrive drive, double omega) => drive.LimitOmega > 0 && System.Math.Abs(omega) >= RotorConstants.AlternatorSpinShare * drive.LimitOmega;
}

/// <summary>
/// The spinning rotor's angular momentum and what it does to the base (plan 458), by the same balance as the servos' links (plan 449): the vessel's angular momentum <c>I w + H</c> (<c>H = sum I_r w_r a_r</c>, the rotors'
/// own, body frame) is what the external torque makes it, so a change of <c>H</c> in a step changes the base's angular velocity the other way (the motor's reaction, the brake's, the blades' share, all through the one
/// balance). With <paramref name="gyroscopic"/> a turning base also turns the momentum held in the body with it (<c>I dw/dt = H x w</c>): the attitude integrator turns the body by <c>w'</c> over the step, so the
/// body-frame momentum the step ends with is the one it began with turned back by that rotation, and <c>w'</c> solves <c>I w' + H' = R(w' dt)^-1 (I w + H)</c> (a fixed point, rounding after a handful of iterations): the
/// inertial angular momentum is kept to rounding. Without it only the exchange of momentum acts. The measurement the step doc asks for (plan 458 Verification, <c>H T / I</c> on the 18 stock rotors) puts the gyroscopic
/// term at 0.01 or less against its 0.10, so the game leaves it off <c>[H]</c> (<see cref="RotorConstants.Gyroscopic"/>); the equation is here, tested, for a craft whose rotors are heavier.
/// </summary>
public static class RotorReaction
{
    /// <summary>The vessel's angular velocity after the rotors' momentum went from <paramref name="momentumBefore"/> to <paramref name="momentumAfter"/> over <paramref name="seconds"/> (all body frame).</summary>
    public static Vec3 Apply(Vec3 angularVelocity, Vec3 momentumBefore, Vec3 momentumAfter, double vesselInertia, double seconds, bool gyroscopic = true)
    {
        if (vesselInertia <= 0)
            return angularVelocity;
        if (!gyroscopic)
            return angularVelocity - (momentumAfter - momentumBefore) / vesselInertia;
        var total = angularVelocity * vesselInertia + momentumBefore;
        var omega = (total - momentumAfter) / vesselInertia;
        for (var i = 0; i < 8; i++)
        {
            var angle = omega.Magnitude * seconds;
            var turned = angle > 0.0 ? Quat.FromAxisAngle(omega, angle).Inverse.Rotate(total) : total;
            omega = (turned - momentumAfter) / vesselInertia;
        }
        return omega;
    }
}
