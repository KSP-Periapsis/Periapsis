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

    /// <summary>Puff colour, cyan for visibility against most backgrounds.</summary>
    public static readonly (double R, double G, double B) Colour = (0.5, 1.0, 1.0);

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

    /// <summary>Opacity of a puff of a given age: 1 at birth, 0 at <see cref="PuffSeconds"/>.</summary>
    public static double Opacity(double ageSeconds) => SysMath.Clamp(1.0 - ageSeconds / PuffSeconds, 0.0, 1.0);
}
