// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Aero;

/// <summary>
/// Synthetic exponential atmosphere (design model — not stock fidelity).
/// <c>ρ(h) = ρ0 exp(−h/H)</c> for <c>0 ≤ h &lt; h_top</c>; <c>ρ = 0</c> for <c>h ≥ h_top</c>.
/// Altitude <c>h = |r| − R</c>. For <c>h &lt; 0</c> (below surface), density is clamped to <c>ρ0</c>.
/// </summary>
public readonly record struct ExponentialAtmosphere(
    double SeaLevelDensity,
    double ScaleHeight,
    double TopAltitude,
    double BodyRadius)
{
    public static ExponentialAtmosphere Create(
        double seaLevelDensity,
        double scaleHeight,
        double topAltitude,
        double bodyRadius)
    {
        if (seaLevelDensity < 0)
            throw new ArgumentOutOfRangeException(nameof(seaLevelDensity));
        if (scaleHeight <= 0)
            throw new ArgumentOutOfRangeException(nameof(scaleHeight));
        if (topAltitude < 0)
            throw new ArgumentOutOfRangeException(nameof(topAltitude));
        if (bodyRadius <= 0)
            throw new ArgumentOutOfRangeException(nameof(bodyRadius), "Atmosphere model requires body radius R > 0.");
        return new ExponentialAtmosphere(seaLevelDensity, scaleHeight, topAltitude, bodyRadius);
    }

    /// <summary>Altitude above spherical surface: <c>|r| − R</c>.</summary>
    public double Altitude(double radialDistanceFromCentre) => radialDistanceFromCentre - BodyRadius;

    public AtmosphereSample SampleAltitude(double altitude)
    {
        if (altitude >= TopAltitude)
            return new AtmosphereSample(0);

        // Below surface: clamp to sea-level density
        if (altitude < 0)
            return new AtmosphereSample(SeaLevelDensity);

        var rho = SeaLevelDensity * System.Math.Exp(-altitude / ScaleHeight);
        return new AtmosphereSample(rho);
    }

    public AtmosphereSample SampleRadialDistance(double radialDistanceFromCentre) =>
        SampleAltitude(Altitude(radialDistanceFromCentre));
}
