namespace Periapsis.Sim.Orbit;

/// <summary>
/// Lightweight classification of two-body geometry about the current dominant body.
/// Neutral names (not save-token strings). Surface/atmosphere checks omitted until
/// optional body radius fields exist (docs/09 §1.3 situation tokens map later).
/// </summary>
public enum OrbitSituation
{
    /// <summary>Bound ellipse: <c>a &gt; 0</c> and <c>0 ≤ e &lt; 1</c>.</summary>
    BoundEllipse = 0,

    /// <summary>Unbound: <c>e ≥ 1</c> or hyperbolic <c>a &lt; 0</c>.</summary>
    Escaping = 1,

    /// <summary>Fallback (e.g. near-parabolic edge not represented, or inconsistent a/e).</summary>
    Other = 2,
}

/// <summary>Pure classifier from classical elements (and optionally μ — unused for min rules).</summary>
public static class OrbitSituationClassifier
{
    /// <summary>
    /// Classify elements about the current dominant attractor.
    /// <list type="bullet">
    /// <item><see cref="OrbitSituation.BoundEllipse"/>: <c>a &gt; 0</c> and <c>e &lt; 1</c></item>
    /// <item><see cref="OrbitSituation.Escaping"/>: <c>a &lt; 0</c> or <c>e ≥ 1</c></item>
    /// <item><see cref="OrbitSituation.Other"/>: otherwise (e.g. a = 0)</item>
    /// </list>
    /// No surface or atmosphere test (optional BodyRecord radius not required this brief).
    /// </summary>
    public static OrbitSituation Classify(OrbitalElements elements)
    {
        var a = elements.SemiMajorAxis;
        var e = elements.Eccentricity;

        if (double.IsNaN(a) || double.IsNaN(e) || e < 0)
            return OrbitSituation.Other;

        if (a < 0 || e >= 1.0)
            return OrbitSituation.Escaping;

        if (a > 0 && e < 1.0)
            return OrbitSituation.BoundEllipse;

        return OrbitSituation.Other;
    }

    /// <summary>Classify from live state energy / eccentricity about μ.</summary>
    public static OrbitSituation Classify(double mu, StateVector relativeState)
    {
        if (mu <= 0)
            return OrbitSituation.Other;

        var r = relativeState.Position.Magnitude;
        if (r == 0)
            return OrbitSituation.Other;

        var energy = 0.5 * relativeState.Velocity.SqrMagnitude - mu / r;
        if (energy >= 0)
            return OrbitSituation.Escaping;
        if (energy < 0)
            return OrbitSituation.BoundEllipse;
        return OrbitSituation.Other;
    }
}
