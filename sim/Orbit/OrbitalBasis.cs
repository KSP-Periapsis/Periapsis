// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Orbit;

/// <summary>
/// Orthonormal orbital local frame from relative state about the current attractor.
/// <para>
/// <b>Handedness (right-handed triad Prograde, Normal, Radial):</b>
/// </para>
/// <list type="bullet">
/// <item><b>Prograde</b> = <c>v / |v|</c></item>
/// <item><b>Normal</b> = <c>(r × v) / |r × v|</c> (orbit-plane normal)</item>
/// <item><b>Radial</b> = <c>Prograde × Normal</c> (completes RH triad; outward for circular equatorial motion in +xy with Normal along +z)</item>
/// </list>
/// Near-radial trajectories (|r × v| ≈ 0) throw.
/// </summary>
public readonly struct OrbitalBasis
{
    public const double DegenerateAngularMomentumEpsilon = 1e-12;

    public OrbitalBasis(Vec3 prograde, Vec3 normal, Vec3 radial)
    {
        Prograde = prograde;
        Normal = normal;
        Radial = radial;
    }

    public Vec3 Prograde { get; }
    public Vec3 Normal { get; }
    public Vec3 Radial { get; }

    /// <summary>
    /// Build basis from position and velocity relative to the attractor (same frame as SOI/rails).
    /// </summary>
    public static OrbitalBasis FromState(Vec3 positionRelative, Vec3 velocityRelative)
    {
        var vMag = velocityRelative.Magnitude;
        if (vMag == 0)
            throw new ArgumentException("Velocity magnitude is zero; prograde undefined.", nameof(velocityRelative));

        var h = Vec3.Cross(positionRelative, velocityRelative);
        var hMag = h.Magnitude;
        if (hMag < DegenerateAngularMomentumEpsilon)
            throw new ArgumentException(
                "Angular momentum near zero (radial trajectory); orbital normal undefined.",
                nameof(positionRelative));

        var prograde = velocityRelative / vMag;
        var normal = h / hMag;
        // Right-handed: Radial = Prograde × Normal
        var radial = Vec3.Cross(prograde, normal);
        // Renormalise radial for numerical hygiene
        radial = radial.Normalized;
        if (radial.SqrMagnitude == 0)
            throw new InvalidOperationException("Failed to form radial axis.");

        return new OrbitalBasis(prograde, normal, radial);
    }

    public static OrbitalBasis FromState(StateVector relativeState) =>
        FromState(relativeState.Position, relativeState.Velocity);

    /// <summary>
    /// Map local Δv components (m/s) to the shared inertial/parent frame:
    /// <c>Δv = dVp·Prograde + dVn·Normal + dVr·Radial</c>.
    /// </summary>
    public Vec3 ToInertial(double deltaVPrograde, double deltaVNormal, double deltaVRadial) =>
        Prograde * deltaVPrograde + Normal * deltaVNormal + Radial * deltaVRadial;
}
