// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Robotics;

namespace Periapsis.Sim.Robotics;

/// <summary>
/// The numbers robotics step 5 (plan 447) has to choose because the part configs and <c>Physics.cfg</c> do not say what they mean. Every one is <c>[H]</c> and lives here, so an owner observation (roadmap
/// section 7, items 2 and 6) changes one place. What the install does state (the drive multipliers, <c>maxMotorOutput</c>, <c>breakingForce</c> and the joint break factors) is read at run time and only
/// scaled by these.
/// </summary>
public static class JointConstants
{
    /// <summary><c>[H]</c> <c>maxMotorOutput</c> is in kilonewtons (a piston) or kilonewton metres (a hinge or rotation servo): this many newtons or newton metres per unit.</summary>
    public const double MotorForceScale = 1000.0;

    /// <summary><c>[H]</c> The drive spring: newton metres per radian (newtons per metre for a piston) for each unit of the part's spring multiplier (the install's 100 gives 1e7, 175 kN m per degree: a 2 t link hanging 1.5 m out under 1 g, 29 kN m, sags 0.17 degrees).</summary>
    public const double SpringBase = 1.0e5;

    /// <summary><c>[H]</c> The drive damper: newton metre seconds per radian (newton seconds per metre) for each unit of the damper multiplier (the install's 20 gives 4e5, critical damping of a 4000 kg m^2 link against that spring).</summary>
    public const double DampingBase = 2.0e4;

    /// <summary><c>[H]</c> The multipliers of a servo whose config gives none (a test fixture; every install servo gives both: 100 and 20 on the hinges, pistons and rotation servos).</summary>
    public const double FallbackSpringMultiplier = 100.0;

    public const double FallbackDampingMultiplier = 20.0;

    /// <summary><c>[H]</c> <c>breakingForce</c> is in kilonewtons and <c>breakingTorque</c> in kilonewton metres (the install's own unit of both is not in its files).</summary>
    public const double BreakingScale = 1000.0;

    /// <summary><c>[H]</c> A joint reports its load (<see cref="JointLoadEvent"/>) from this share of its limit.</summary>
    public const double LoadWarningRatio = 0.7;

    /// <summary><c>[H]</c> An overloaded joint is released again when its load falls under this share of its limit (so a load that sits at the limit does not raise the overload on every step).</summary>
    public const double OverloadReleaseRatio = 0.9;

    /// <summary>The smallest share of a link's own inertia the free-base reduced inertia may fall to (the numerical guard of <c>J - |B|^2 / I</c>; the exact value is positive).</summary>
    public const double MinReducedInertiaShare = 1e-3;
}

/// <summary>The drive of one joint in SI units: spring and damper, the motor's largest output and the hardest rate the joint can turn or slide at.</summary>
/// <param name="Spring">Newton metres per radian, or newtons per metre.</param>
/// <param name="Damping">Newton metre seconds per radian, or newton seconds per metre.</param>
/// <param name="MaxForce">The motor's largest output (N m or N); 0 or less is a motor that cannot push at all.</param>
/// <param name="RateLimit">The hardest rate (rad/s or m/s) the joint reaches; 0 or less for none.</param>
public readonly record struct JointDrive(double Spring, double Damping, double MaxForce, double RateLimit);

/// <summary>What one joint step produced.</summary>
/// <param name="Coordinate">The coordinate after the step (rad or m).</param>
/// <param name="Rate">The rate after the step.</param>
/// <param name="DriveForce">The force or torque the drive asked of the joint at the end of the step, after the motor limit.</param>
/// <param name="Saturated">The motor reached its limit during the step.</param>
/// <param name="StopImpulse">The impulse a hard stop gave the link this step (N m s or N s, signed along the coordinate), 0 when none; the base takes the opposite.</param>
public readonly record struct JointStepResult(double Coordinate, double Rate, double DriveForce, bool Saturated, double StopImpulse);

/// <summary>
/// The dynamics of one servo joint in reduced coordinates (plan 447, robotics step 5): one coordinate <c>q</c> and rate per joint, a drive that is a spring-damper toward a command with a motor limit, an external load,
/// hard stops. Pure and closed form: the unsaturated equation <c>J q'' + c q' + k (q - q_eq) = 0</c> is advanced by its exact solution (under-, critically and over-damped), stable at any stiffness and any step, so no
/// sub-steps. The motor limit is handled in at most two phases per step (the exact solution up to the instant the drive reaches the limit, then constant force), first-order accurate in the step for a motor that saturates
/// inside it and exact otherwise.
/// </summary>
public static class JointDynamics
{
    /// <summary>
    /// The drive of <paramref name="spec"/> for the player's <paramref name="settings"/>: the config's multipliers (or the player's) times <see cref="JointConstants.SpringBase"/> and
    /// <see cref="JointConstants.DampingBase"/>, the motor output the config states (times the player's torque limit) and the hardest traverse speed, in SI units.
    /// </summary>
    public static JointDrive DriveOf(RoboticServoSpec spec, RoboticSettings settings)
    {
        Guard.ThrowIfNull(spec);
        Guard.ThrowIfNull(settings);
        var spring = settings.Spring ?? spec.SpringMultiplier ?? JointConstants.FallbackSpringMultiplier;
        var damping = settings.Damping ?? spec.DampingMultiplier ?? JointConstants.FallbackDampingMultiplier;
        var share = settings.TorqueLimit is { } limit ? System.Math.Clamp(limit, 0.0, 1.0) : 1.0;
        var unit = spec.IsLinear ? 1.0 : System.Math.PI / 180.0;
        return new JointDrive(
            System.Math.Max(0.0, spring) * JointConstants.SpringBase,
            System.Math.Max(0.0, damping) * JointConstants.DampingBase,
            System.Math.Max(0.0, spec.MaxMotorOutput) * share * JointConstants.MotorForceScale,
            spec.TraverseMax * unit);
    }

    /// <summary>
    /// Advances <paramref name="coordinate"/> and <paramref name="rate"/> by <paramref name="dt"/> toward <paramref name="command"/> under the drive, the external <paramref name="load"/> (a force or torque along the
    /// coordinate: gravity, aerodynamic and thrust loads of what the joint carries) and the hard limits. <paramref name="inertia"/> is the joint's effective inertia (the link's, reduced by the base's when the base is free).
    /// </summary>
    public static JointStepResult Step(double coordinate, double rate, double command, double inertia, double load, JointDrive drive, double lower, double upper, double dt)
    {
        if (dt <= 0)
            return new JointStepResult(coordinate, rate, 0.0, false, 0.0);
        var j = System.Math.Max(inertia, 1e-9);
        var k = drive.Spring;
        var c = drive.Damping;
        var limit = drive.MaxForce;
        var qEq = k > 1e-12 ? command + load / k : command;

        var (q1, v1) = Unsaturated(coordinate, rate, qEq, command, j, load, k, c, dt);
        var start = DriveForceOf(k, c, command, coordinate, rate);
        var end = DriveForceOf(k, c, command, q1, v1);
        var saturated = System.Math.Abs(start) > limit || System.Math.Abs(end) > limit;
        var q = q1;
        var v = v1;
        var driveForce = end;
        if (saturated)
        {
            var tc = 0.0;
            var qs = coordinate;
            var vs = rate;
            if (System.Math.Abs(start) <= limit)
            {
                // The instant the drive reaches the limit, by bisection on the exact solution (deterministic: a fixed number of halvings).
                double lo = 0.0, hi = dt;
                for (var i = 0; i < 40; i++)
                {
                    var mid = 0.5 * (lo + hi);
                    var (qm, vm) = Unsaturated(coordinate, rate, qEq, command, j, load, k, c, mid);
                    if (System.Math.Abs(DriveForceOf(k, c, command, qm, vm)) > limit)
                        hi = mid;
                    else
                        lo = mid;
                }
                tc = lo;
                (qs, vs) = Unsaturated(coordinate, rate, qEq, command, j, load, k, c, tc);
            }
            var atSwitch = DriveForceOf(k, c, command, qs, vs);
            var sign = Sign(System.Math.Abs(atSwitch) > 0.0 ? atSwitch : end);
            var applied = sign * limit;
            var a = (applied + load) / j;
            var rest = dt - tc;
            q = qs + vs * rest + 0.5 * a * rest * rest;
            v = vs + a * rest;
            driveForce = applied;
        }

        if (drive.RateLimit > 0 && System.Math.Abs(v) > drive.RateLimit)
            v = System.Math.Sign(v) * drive.RateLimit;

        var impulse = 0.0;
        if (q < lower)
        {
            q = lower;
            if (v < 0)
            {
                impulse = -j * v;
                v = 0.0;
            }
        }
        else if (q > upper)
        {
            q = upper;
            if (v > 0)
            {
                impulse = -j * v;
                v = 0.0;
            }
        }
        return new JointStepResult(q, v, driveForce, saturated, impulse);
    }

    private static double Sign(double x) => x < 0 ? -1.0 : 1.0;

    private static double DriveForceOf(double k, double c, double command, double q, double v) => k * (command - q) - c * v;

    /// <summary>The exact solution of <c>J q'' = k (command - q) - c q' + load</c> after <paramref name="t"/> seconds, from <paramref name="q0"/> and <paramref name="v0"/> (no motor limit).</summary>
    public static (double Q, double V) Unsaturated(double q0, double v0, double qEq, double command, double j, double load, double k, double c, double t)
    {
        if (t <= 0)
            return (q0, v0);
        if (k <= 1e-12)
        {
            // No spring: the damper and the load alone. A damper gives a terminal rate load / c; with none the load accelerates the joint without bound.
            if (c <= 1e-12)
            {
                var a = load / j;
                return (q0 + v0 * t + 0.5 * a * t * t, v0 + a * t);
            }
            var vInf = load / c;
            var tau = j / c;
            var e = System.Math.Exp(-t / tau);
            return (q0 + vInf * t + (v0 - vInf) * tau * (1.0 - e), vInf + (v0 - vInf) * e);
        }

        var x0 = q0 - qEq;
        var w0 = System.Math.Sqrt(k / j);
        var zeta = c / (2.0 * System.Math.Sqrt(k * j));
        double x, v;
        if (System.Math.Abs(zeta - 1.0) < 1e-9)
        {
            var e = System.Math.Exp(-w0 * t);
            var b = v0 + w0 * x0;
            x = e * (x0 + b * t);
            v = e * (v0 - w0 * b * t);
        }
        else if (zeta < 1.0)
        {
            var wd = w0 * System.Math.Sqrt(1.0 - zeta * zeta);
            var e = System.Math.Exp(-zeta * w0 * t);
            var cos = System.Math.Cos(wd * t);
            var sin = System.Math.Sin(wd * t);
            x = e * (x0 * cos + (v0 + zeta * w0 * x0) / wd * sin);
            v = e * (v0 * cos - (w0 * w0 * x0 + zeta * w0 * v0) / wd * sin);
        }
        else
        {
            var s = w0 * System.Math.Sqrt(zeta * zeta - 1.0);
            var r1 = -zeta * w0 + s;
            var r2 = -zeta * w0 - s;
            var aCoef = (v0 - r2 * x0) / (r1 - r2);
            var bCoef = (r1 * x0 - v0) / (r1 - r2);
            var e1 = System.Math.Exp(r1 * t);
            var e2 = System.Math.Exp(r2 * t);
            x = aCoef * e1 + bCoef * e2;
            v = aCoef * r1 * e1 + bCoef * r2 * e2;
        }
        return (qEq + x, v);
    }

    /// <summary>The share of a joint's limits its load uses: the larger of force over <paramref name="forceLimit"/> and torque over <paramref name="torqueLimit"/>; a limit of 0 or less is not judged.</summary>
    public static double LoadRatio(double force, double torque, double forceLimit, double torqueLimit)
    {
        var ratio = 0.0;
        if (forceLimit > 0)
            ratio = force / forceLimit;
        if (torqueLimit > 0)
            ratio = System.Math.Max(ratio, torque / torqueLimit);
        return ratio;
    }
}

/// <summary>A joint carrying a load worth reporting (plan 447): <see cref="Ratio"/> is its share of the joint's limit (force in N, torque in N m).</summary>
public readonly record struct JointLoadEvent(string PartId, double Force, double Torque, double Ratio)
{
    /// <summary>The load is over the joint's limit: <c>JointOverload</c>.</summary>
    public bool IsOverload => Ratio > 1.0;
}
