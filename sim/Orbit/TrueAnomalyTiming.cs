// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Orbit;

/// <summary>
/// Time of flight along an elliptical orbit to a target true anomaly (radians).
/// Multi-rev policy: <b>next future occurrence only</b> — returns <c>Δt</c> in <c>[0, T)</c>.
/// When the orbit is already at the target (within a small angle ε), returns <c>0</c> (not a full period).
/// </summary>
public static class TrueAnomalyTiming
{
    private const double AngleEpsilon = 1e-12;

    /// <summary>
    /// Seconds from the elements' epoch state until true anomaly <paramref name="nuTargetRadians"/>
    /// is next reached (ellipse only).
    /// </summary>
    public static double TimeToTrueAnomaly(OrbitalElements elements, double mu, double nuTargetRadians)
    {
        if (mu <= 0)
            throw new ArgumentOutOfRangeException(nameof(mu), "μ must be > 0.");
        if (elements.Eccentricity < 0 || elements.Eccentricity >= 1.0 - OrbitalMath.DegenerateEpsilon)
            throw new ArgumentException("TimeToTrueAnomaly requires a bound ellipse (0 ≤ e < 1).", nameof(elements));
        if (elements.SemiMajorAxis <= 0)
            throw new ArgumentException("Elliptical SMA must be positive.", nameof(elements));

        var n = TwoBody.MeanMotion(mu, elements.SemiMajorAxis);
        var e = elements.Eccentricity;

        var M0 = OrbitalMath.WrapTwoPi(elements.MeanAnomaly);
        var Mt = OrbitalMath.WrapTwoPi(MeanAnomalyFromTrueAnomaly(nuTargetRadians, e));
        var dM = OrbitalMath.WrapTwoPi(Mt - M0);

        // Already at target → Δt = 0 (not full period)
        if (dM < AngleEpsilon || dM > OrbitalMath.TwoPi - AngleEpsilon)
            return 0;

        return dM / n;
    }

    /// <summary>True anomaly (radians, [0, 2π)) at the elements' epoch from mean anomaly.</summary>
    public static double TrueAnomalyAtEpoch(OrbitalElements elements)
    {
        if (elements.Eccentricity < 0 || elements.Eccentricity >= 1.0 - OrbitalMath.DegenerateEpsilon)
            throw new ArgumentException("TrueAnomalyAtEpoch requires a bound ellipse.", nameof(elements));

        var M = OrbitalMath.WrapTwoPi(elements.MeanAnomaly);
        var E = TwoBody.SolveKeplerElliptical(M, elements.Eccentricity);
        return TrueAnomalyFromEccentricAnomaly(E, elements.Eccentricity);
    }

    /// <summary>Mean anomaly from true anomaly (ellipse, both radians; M wrapped to [0, 2π)).</summary>
    public static double MeanAnomalyFromTrueAnomaly(double trueAnomalyRadians, double eccentricity)
    {
        if (eccentricity < 0 || eccentricity >= 1.0 - OrbitalMath.DegenerateEpsilon)
            throw new ArgumentOutOfRangeException(nameof(eccentricity), "Requires 0 ≤ e < 1.");

        var nu = OrbitalMath.WrapTwoPi(trueAnomalyRadians);
        var cosNu = System.Math.Cos(nu);
        var sinNu = System.Math.Sin(nu);
        var denom = 1.0 + eccentricity * cosNu;
        var cosE = (eccentricity + cosNu) / denom;
        var sinE = (System.Math.Sqrt(1.0 - eccentricity * eccentricity) * sinNu) / denom;
        var E = System.Math.Atan2(sinE, cosE);
        return OrbitalMath.WrapTwoPi(E - eccentricity * System.Math.Sin(E));
    }

    /// <summary>True anomaly from eccentric anomaly (ellipse).</summary>
    public static double TrueAnomalyFromEccentricAnomaly(double eccentricAnomaly, double eccentricity)
    {
        if (eccentricity < 0 || eccentricity >= 1.0 - OrbitalMath.DegenerateEpsilon)
            throw new ArgumentOutOfRangeException(nameof(eccentricity), "Requires 0 ≤ e < 1.");

        var cosE = System.Math.Cos(eccentricAnomaly);
        var sinE = System.Math.Sin(eccentricAnomaly);
        var cosNu = (cosE - eccentricity) / (1.0 - eccentricity * cosE);
        var sinNu = (System.Math.Sqrt(1.0 - eccentricity * eccentricity) * sinE) / (1.0 - eccentricity * cosE);
        return OrbitalMath.WrapTwoPi(System.Math.Atan2(sinNu, cosNu));
    }
}
