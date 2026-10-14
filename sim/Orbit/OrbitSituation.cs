// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Orbit;

/// <summary>
/// Lightweight classification of two-body geometry about the current dominant body.
/// Neutral names (not stock save-token strings).
/// </summary>
public enum OrbitSituation
{
    /// <summary>Bound ellipse: <c>a &gt; 0</c> and <c>0 ≤ e &lt; 1</c>.</summary>
    BoundEllipse = 0,

    /// <summary>Unbound: <c>e ≥ 1</c> or hyperbolic <c>a &lt; 0</c>.</summary>
    Escaping = 1,

    /// <summary>Fallback (e.g. near-parabolic edge not represented, or inconsistent a/e).</summary>
    Other = 2,

    /// <summary>
    /// Free-play pad / surface: low altitude and low speed relative to body centre
    /// (toy non-rotating body — not stock "Landed" fidelity).
    /// </summary>
    Landed = 3,
}

/// <summary>Pure classifier from classical elements / live state / surface thresholds.</summary>
public static class OrbitSituationClassifier
{
    /// <summary>Default altitude above surface (m) for <see cref="OrbitSituation.Landed"/>.</summary>
    public const double DefaultSurfaceAltitudeThreshold = 50.0;

    /// <summary>Default speed (m/s) for <see cref="OrbitSituation.Landed"/>.</summary>
    public const double DefaultSurfaceSpeedThreshold = 5.0;

    /// <summary>
    /// Classify elements about the current dominant attractor.
    /// <list type="bullet">
    /// <item><see cref="OrbitSituation.BoundEllipse"/>: <c>a &gt; 0</c> and <c>e &lt; 1</c></item>
    /// <item><see cref="OrbitSituation.Escaping"/>: <c>a &lt; 0</c> or <c>e ≥ 1</c></item>
    /// <item><see cref="OrbitSituation.Other"/>: otherwise (e.g. a = 0)</item>
    /// </list>
    /// No surface test (use <see cref="Classify(double, StateVector, double, double, double)"/> for pad).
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

    /// <summary>
    /// Surface-aware classify: if altitude above <paramref name="bodyRadius"/> is below
    /// <paramref name="altitudeThreshold"/> and speed below <paramref name="speedThreshold"/>,
    /// returns <see cref="OrbitSituation.Landed"/>; else energy-based orbit classify.
    /// </summary>
    public static OrbitSituation Classify(
        double mu,
        StateVector relativeState,
        double bodyRadius,
        double altitudeThreshold = DefaultSurfaceAltitudeThreshold,
        double speedThreshold = DefaultSurfaceSpeedThreshold)
    {
        if (bodyRadius > 0 && altitudeThreshold >= 0 && speedThreshold >= 0)
        {
            var r = relativeState.Position.Magnitude;
            var alt = r - bodyRadius;
            var speed = relativeState.Velocity.Magnitude;
            if (alt <= altitudeThreshold && speed <= speedThreshold)
                return OrbitSituation.Landed;
        }

        return Classify(mu, relativeState);
    }
}
