// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Orbit;

/// <summary>
/// Coplanar circular relative phase helpers (docs/09 §2.10 phasing extension — textbook).
/// </summary>
/// <remarks>
/// <para><b>Sign convention:</b> phase angle is <c>ν_target − ν_chaser</c>, wrapped.
/// <see cref="PhaseAngle"/> returns the principal value in <c>(−π, π]</c>.
/// <b>Positive</b> means the target is <b>ahead</b> of the chaser in the prograde sense
/// (larger true anomaly along the shared orbit direction).</para>
/// </remarks>
public static class RelativePhase
{
    /// <summary>Default mutual-plane tolerance for coplanar checks (radians of mutual inclination).</summary>
    public const double DefaultCoplanarToleranceRadians = 1e-6;

    /// <summary>
    /// Phase of target ahead of chaser: <c>WrapToPi(ν_target − ν_chaser)</c> ∈ (−π, π].
    /// Positive = target ahead prograde.
    /// </summary>
    public static double PhaseAngle(double chaserTrueAnomaly, double targetTrueAnomaly) =>
        OrbitalMath.WrapPi(targetTrueAnomaly - chaserTrueAnomaly);

    /// <summary>
    /// Phase from body-relative states on a shared attractor. Uses planar polar angles of position
    /// in the mean angular-momentum frame. Throws if non-coplanar beyond <paramref name="coplanarToleranceRadians"/>.
    /// </summary>
    public static double PhaseAngleFromStates(
        Vec3 rChaser,
        Vec3 vChaser,
        Vec3 rTarget,
        Vec3 vTarget,
        double coplanarToleranceRadians = DefaultCoplanarToleranceRadians)
    {
        EnsureCoplanar(rChaser, vChaser, rTarget, vTarget, coplanarToleranceRadians);
        var nu1 = PlanarAngle(rChaser, vChaser);
        var nu2 = PlanarAngle(rTarget, vTarget);
        return PhaseAngle(nu1, nu2);
    }

    /// <summary>
    /// Target state relative to chaser in the same body-centred frame:
    /// <c>r_rel = r_target − r_chaser</c>, <c>v_rel = v_target − v_chaser</c>.
    /// </summary>
    public static StateVector RelativeState(StateVector chaser, StateVector target) =>
        new(target.Position - chaser.Position, target.Velocity - chaser.Velocity);

    /// <summary>
    /// Relative state of two element sets about the same attractor at a common absolute time.
    /// </summary>
    public static StateVector RelativeState(
        double mu,
        OrbitalElements chaser,
        OrbitalElements target,
        double universalTime)
    {
        if (chaser.BodyRefId != target.BodyRefId)
            throw new InvalidOperationException("RelativeState requires the same BodyRefId.");
        var c = TwoBody.StateFromElements(mu, chaser, universalTime);
        var t = TwoBody.StateFromElements(mu, target, universalTime);
        return RelativeState(c, t);
    }

    internal static void EnsureCoplanar(
        Vec3 r1, Vec3 v1, Vec3 r2, Vec3 v2, double toleranceRadians)
    {
        var h1 = Vec3.Cross(r1, v1);
        var h2 = Vec3.Cross(r2, v2);
        if (h1.SqrMagnitude == 0 || h2.SqrMagnitude == 0)
            throw new InvalidOperationException("Zero angular momentum; cannot define orbit plane.");

        var u1 = h1.Normalized;
        var u2 = h2.Normalized;
        var cosI = System.Math.Clamp(System.Math.Abs(Vec3.Dot(u1, u2)), -1.0, 1.0);
        var mutual = System.Math.Acos(cosI);
        if (mutual > toleranceRadians)
            throw new InvalidOperationException(
                $"States are not coplanar within {toleranceRadians} rad (mutual plane angle {mutual}).");
    }

    /// <summary>In-plane polar angle of position in the orbit plane.</summary>
    internal static double PlanarAngle(Vec3 r, Vec3 v)
    {
        var h = Vec3.Cross(r, v);
        if (h.SqrMagnitude == 0)
            throw new InvalidOperationException("Zero angular momentum.");

        var z = Vec3.UnitZ;
        var n = Vec3.Cross(z, h);
        Vec3 xHat;
        if (n.SqrMagnitude < 1e-30)
        {
            xHat = new Vec3(1, 0, 0);
            var hHat = h.Normalized;
            xHat = (xHat - hHat * Vec3.Dot(xHat, hHat));
            if (xHat.SqrMagnitude < 1e-30)
                xHat = new Vec3(0, 1, 0);
            xHat = xHat.Normalized;
        }
        else
        {
            xHat = n.Normalized;
        }

        var yHat = Vec3.Cross(h.Normalized, xHat).Normalized;
        var x = Vec3.Dot(r, xHat);
        var y = Vec3.Dot(r, yHat);
        return OrbitalMath.WrapTwoPi(System.Math.Atan2(y, x));
    }
}
