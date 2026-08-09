namespace Periapsis.Sim.Orbit;

/// <summary>
/// Textbook Hohmann intercept phasing for coplanar circular orbits (docs/09 §2.10).
/// Lead angle is independent of μ (cancels between mean motion and transfer time).
/// </summary>
/// <remarks>
/// Transfer time <c>T_t = π √(a_t³/μ)</c>, <c>a_t = (r₁+r₂)/2</c>.
/// Target mean motion <c>n₂ = √(μ/r₂³)</c>.
/// Required lead (target ahead of chaser at departure):
/// <c>φ = π − n₂ T_t = π ( 1 − (a_t / r₂)^{3/2} )</c>, then wrapped to (−π, π].
/// Positive φ = target ahead prograde at the departure epoch.
/// For outward transfers (r₂ &gt; r₁) typically 0 &lt; φ &lt; π; inward may be negative.
/// </remarks>
public static class HohmannPhase
{
    private const double AngleEpsilon = 1e-12;

    /// <summary>
    /// Required phase angle φ = ν_target − ν_chaser at Hohmann departure (radians, (−π, π]).
    /// </summary>
    public static double RequiredLeadAngle(double radius1, double radius2)
    {
        if (radius1 <= 0)
            throw new ArgumentOutOfRangeException(nameof(radius1));
        if (radius2 <= 0)
            throw new ArgumentOutOfRangeException(nameof(radius2));
        if (System.Math.Abs(radius2 - radius1) < 1e-12 * System.Math.Max(radius1, radius2))
            throw new ArgumentOutOfRangeException(nameof(radius2), "r1 and r2 must differ.");

        var aT = 0.5 * (radius1 + radius2);
        var ratio = aT / radius2;
        var phi = System.Math.PI * (1.0 - System.Math.Pow(ratio, 1.5));
        return OrbitalMath.WrapPi(phi);
    }

    /// <summary>
    /// Smallest wait Δt ≥ 0 until a circular chaser and a target on circular radius r₂
    /// have the Hohmann lead phase. Target anomaly advances as ν₂(t) = ν₂₀ + n₂ t.
    /// Already at phase → 0.
    /// </summary>
    /// <param name="chaserElements">Near-circular chaser elements (r₁ ≈ a).</param>
    /// <param name="targetTrueAnomaly">Target true anomaly on the r₂ circle at the chaser epoch (radians).</param>
    /// <param name="mu">Gravitational parameter.</param>
    /// <param name="targetRadius">Circular target orbit radius r₂.</param>
    public static double TimeToHohmannPhase(
        OrbitalElements chaserElements,
        double targetTrueAnomaly,
        double mu,
        double targetRadius)
    {
        if (mu <= 0)
            throw new ArgumentOutOfRangeException(nameof(mu));
        if (targetRadius <= 0)
            throw new ArgumentOutOfRangeException(nameof(targetRadius));
        if (chaserElements.Eccentricity > HohmannCircularTolerance)
            throw new ArgumentException(
                $"Chaser must be nearly circular (e ≤ {HohmannCircularTolerance}).", nameof(chaserElements));
        if (chaserElements.SemiMajorAxis <= 0)
            throw new ArgumentException("Chaser SMA must be positive.", nameof(chaserElements));

        var r1 = chaserElements.SemiMajorAxis;
        var phiReq = RequiredLeadAngle(r1, targetRadius);

        var nu1 = TrueAnomalyTiming.TrueAnomalyAtEpoch(chaserElements);
        var nu2 = OrbitalMath.WrapTwoPi(targetTrueAnomaly);
        var phase0 = OrbitalMath.WrapTwoPi(nu2 - nu1); // [0, 2π)
        var phaseTarget = OrbitalMath.WrapTwoPi(phiReq);

        var n1 = TwoBody.MeanMotion(mu, r1);
        var n2 = TwoBody.MeanMotion(mu, targetRadius);
        return TimeToRelativePhase(phase0, phaseTarget, n1, n2);
    }

    /// <summary>Same as <see cref="TimeToHohmannPhase"/> using a second circular vessel's elements.</summary>
    public static double TimeToHohmannPhase(
        OrbitalElements chaserElements,
        OrbitalElements targetElements,
        double mu)
    {
        if (targetElements.Eccentricity > HohmannCircularTolerance)
            throw new ArgumentException(
                $"Target must be nearly circular (e ≤ {HohmannCircularTolerance}).", nameof(targetElements));
        if (targetElements.SemiMajorAxis <= 0)
            throw new ArgumentException("Target SMA must be positive.", nameof(targetElements));

        var nu2 = TrueAnomalyTiming.TrueAnomalyAtEpoch(targetElements);
        return TimeToHohmannPhase(chaserElements, nu2, mu, targetElements.SemiMajorAxis);
    }

    /// <summary>Eccentricity ceiling for circular phasing (matches planner order of magnitude).</summary>
    public const double HohmannCircularTolerance = 1e-6;

    /// <summary>
    /// Wait until relative phase φ(t) = ν₂−ν₁ reaches <paramref name="phaseTarget"/> (both in [0,2π) sense).
    /// φ(t) = phase0 + (n₂−n₁)t. Returns smallest Δt ≥ 0; already matched → 0.
    /// </summary>
    public static double TimeToRelativePhase(
        double phase0,
        double phaseTarget,
        double nChaser,
        double nTarget)
    {
        var omega = nTarget - nChaser;
        if (System.Math.Abs(omega) < 1e-18)
            throw new ArgumentException("Mean motions are equal; relative phase does not evolve.");

        phase0 = OrbitalMath.WrapTwoPi(phase0);
        phaseTarget = OrbitalMath.WrapTwoPi(phaseTarget);

        // omega * t ≡ (phaseTarget - phase0) (mod 2π), t ≥ 0
        var delta = OrbitalMath.WrapTwoPi(phaseTarget - phase0); // [0, 2π)

        if (delta < AngleEpsilon || delta > OrbitalMath.TwoPi - AngleEpsilon)
            return 0;

        if (omega > 0)
            return delta / omega;

        // omega < 0: use delta - 2π so quotient is ≥ 0
        return (delta - OrbitalMath.TwoPi) / omega;
    }
}
