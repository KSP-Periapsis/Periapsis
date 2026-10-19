// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using SysMath = System.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// RCS puffs (plans 029 and 150): which thrusters puff, along which direction, how long and how strongly. The firing arrays
/// are the session's per-thruster duty cycles; a head draws one short puff at each thruster whose duty is up. Shared by the heads (plan 277).
/// </summary>
public static class RcsPuffRules
{
    /// <summary>Duty at or below which a thruster is not firing.</summary>
    public const double MinDuty = 0.001;

    /// <summary>How long a puff lasts before it has faded, seconds of real time.</summary>
    public const double PuffSeconds = 0.3;

    /// <summary>Length of the puff, metres.</summary>
    public const double PuffLengthMetres = 0.5;

    /// <summary>Jet colour: whitish grey (plan 370; was cyan). Lit by the sun, not glowing.</summary>
    public static readonly (double R, double G, double B) Colour = (0.92, 0.93, 0.95);

    /// <summary>
    /// The duty of every thruster: the larger of its translation and torque duty. Either array may be null or shorter than the list
    /// (a missing entry is 0).
    /// </summary>
    public static double[] CombineDuty(double[]? translation, double[]? torque, int thrusterCount)
    {
        var combined = new double[thrusterCount];
        for (var i = 0; i < thrusterCount; i++)
        {
            var t = translation is not null && i < translation.Length ? translation[i] : 0.0;
            var q = torque is not null && i < torque.Length ? torque[i] : 0.0;
            combined[i] = SysMath.Max(t, q);
        }
        return combined;
    }

    /// <summary>Whether a thruster with this duty puffs.</summary>
    public static bool IsFiring(double duty) => duty > MinDuty;

    /// <summary>
    /// The direction the exhaust leaves a thruster, in the body frame (plan 150): the thruster's direction is where it pushes the craft, so the
    /// exhaust goes the other way. A thruster with no direction (omnidirectional) puffs along body +Y, the old fallback.
    /// </summary>
    public static Vec3 ExhaustDirection(Vec3 pushDirection) =>
        pushDirection.SqrMagnitude < 0.001 ? Vec3.UnitY * -1.0 : pushDirection.Normalized * -1.0;

    /// <summary>Length of a jet at full duty, metres (plan 370 [H]: a cone about the size of a small flashlight beam).</summary>
    public const double JetFullLengthMetres = 1.4;

    /// <summary>Peak opacity of a jet at full duty (plan 370 [H]); it stays visible down to the firing threshold.</summary>
    public const double JetFullOpacity = 0.55;

    /// <summary>Thrust that draws a jet of <see cref="JetFullLengthMetres"/> at full duty (newtons; one RV-105 nozzle, a quarter of the block's kilonewton).</summary>
    public const double JetReferenceThrustNewtons = 250.0;

    /// <summary>How much longer or shorter a nozzle of this thrust draws its jet than the reference: thrust to the power 0.35, within 0.3 to 1.8.</summary>
    public static double ThrustScale(double thrustNewtons) =>
        thrustNewtons > 0.0 ? SysMath.Clamp(SysMath.Pow(thrustNewtons / JetReferenceThrustNewtons, 0.35), 0.3, 1.8) : 1.0;

    /// <summary>Length of the jet at this duty: 35 % of full at the threshold, rising to full, scaled by the nozzle's thrust.</summary>
    public static double JetLengthMetres(double duty, double thrustNewtons = JetReferenceThrustNewtons) =>
        JetFullLengthMetres * ThrustScale(thrustNewtons) * (0.35 + 0.65 * SysMath.Clamp(duty, 0.0, 1.0));

    /// <summary>Opacity of the jet at this duty: a quarter of full at the threshold, rising to full.</summary>
    public static double JetOpacity(double duty) => JetFullOpacity * (0.25 + 0.75 * SysMath.Clamp(duty, 0.0, 1.0));

    /// <summary>Opacity of a puff of a given age: 1 at birth, 0 at <see cref="PuffSeconds"/>.</summary>
    public static double Opacity(double ageSeconds) => SysMath.Clamp(1.0 - ageSeconds / PuffSeconds, 0.0, 1.0);
}
