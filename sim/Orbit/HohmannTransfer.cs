// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Orbit;

/// <summary>
/// Textbook coplanar Hohmann transfer between two circular orbits (docs/09 §2.10).
/// Synthetic μ only; no stock body data.
/// </summary>
/// <remarks>
/// Formulae (same attractor, radii r₁, r₂ &gt; 0, r₁ ≠ r₂):
/// <list type="bullet">
/// <item><c>a_t = (r₁ + r₂) / 2</c></item>
/// <item><c>v_c,i = √(μ / r_i)</c> circular speeds</item>
/// <item><c>v_t,i = √(μ (2/r_i − 1/a_t))</c> transfer speeds at each radius (vis-viva)</item>
/// <item><c>Δv₁ = v_t,1 − v_c,1</c> signed prograde at departure (positive raises orbit)</item>
/// <item><c>Δv₂ = v_c,2 − v_t,2</c> signed prograde at arrival circularisation</item>
/// <item><c>T_t = π √(a_t³ / μ)</c> half period of the transfer ellipse</item>
/// </list>
/// Inward transfers (r₂ &lt; r₁) yield negative Δv components (retrograde burns).
/// </remarks>
public readonly record struct HohmannTransferResult(
    double DeltaV1Prograde,
    double DeltaV2Prograde,
    double TransferSemiMajorAxis,
    double TransferTime,
    double Radius1,
    double Radius2,
    double Mu)
{
    public double TotalDeltaVMagnitude =>
        System.Math.Abs(DeltaV1Prograde) + System.Math.Abs(DeltaV2Prograde);
}

/// <summary>Coplanar circular→circular Hohmann planner (magnitudes and transfer time only).</summary>
public static class HohmannTransfer
{
    /// <summary>
    /// Compute Hohmann burns and transfer time for circular radii <paramref name="radius1"/> → <paramref name="radius2"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Non-positive μ or radii, or equal radii.</exception>
    public static HohmannTransferResult Plan(double mu, double radius1, double radius2)
    {
        if (mu <= 0)
            throw new ArgumentOutOfRangeException(nameof(mu), "μ must be positive.");
        if (radius1 <= 0)
            throw new ArgumentOutOfRangeException(nameof(radius1), "r1 must be positive.");
        if (radius2 <= 0)
            throw new ArgumentOutOfRangeException(nameof(radius2), "r2 must be positive.");
        if (System.Math.Abs(radius2 - radius1) < 1e-12 * System.Math.Max(radius1, radius2))
            throw new ArgumentOutOfRangeException(nameof(radius2), "r1 and r2 must differ (zero-burn Hohmann rejected).");

        var aT = 0.5 * (radius1 + radius2);
        var vC1 = System.Math.Sqrt(mu / radius1);
        var vC2 = System.Math.Sqrt(mu / radius2);
        var vT1 = VisViva(mu, radius1, aT);
        var vT2 = VisViva(mu, radius2, aT);

        // Signed prograde components
        var dv1 = vT1 - vC1;
        var dv2 = vC2 - vT2;
        var transferTime = System.Math.PI * System.Math.Sqrt(aT * aT * aT / mu);

        return new HohmannTransferResult(dv1, dv2, aT, transferTime, radius1, radius2, mu);
    }

    /// <summary>Vis-viva speed at radius <paramref name="r"/> on conic with SMA <paramref name="a"/>.</summary>
    public static double VisViva(double mu, double r, double a)
    {
        if (mu <= 0)
            throw new ArgumentOutOfRangeException(nameof(mu));
        if (r <= 0)
            throw new ArgumentOutOfRangeException(nameof(r));
        if (a == 0)
            throw new ArgumentOutOfRangeException(nameof(a));
        return System.Math.Sqrt(mu * (2.0 / r - 1.0 / a));
    }
}
