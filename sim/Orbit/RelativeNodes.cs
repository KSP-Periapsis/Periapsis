// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Orbit;

/// <summary>
/// Plan 739: the relative ascending and descending nodes of an orbit against a target's orbit about the same body: the two points where the orbit crosses the target's orbital plane
/// (the ascending node is where it passes from below that plane to above it, the plane's normal being the target's angular momentum), and the angle between the two planes.
/// </summary>
public readonly record struct RelativeNodes(Vec3 AscendingPosition, Vec3 DescendingPosition, double RelativeInclinationRadians)
{
    /// <summary>Planes closer than this (radians) have no defined line of nodes.</summary>
    public const double MinInclinationRadians = 1e-6;

    /// <summary>
    /// The nodes of the bound orbit <paramref name="self"/> against a plane with normal <paramref name="targetAngularMomentum"/>, at <paramref name="ut"/>. Positions are inertial metres from the
    /// body's centre. Null for an open orbit or when the two planes coincide.
    /// </summary>
    public static RelativeNodes? Compute(double mu, OrbitalElements self, Vec3 targetAngularMomentum, double ut)
    {
        if (mu <= 0.0 || self.Eccentricity >= 1.0 - 1e-9 || self.SemiMajorAxis <= 0.0 || targetAngularMomentum.Magnitude < 1e-9)
            return null;
        var state = TwoBody.StateFromElements(mu, self, ut);
        var h = Vec3.Cross(state.Position, state.Velocity);
        var hLength = h.Magnitude;
        if (hLength < 1e-9)
            return null;
        var cosInclination = System.Math.Clamp(Vec3.Dot(h, targetAngularMomentum) / (hLength * targetAngularMomentum.Magnitude), -1.0, 1.0);
        var inclination = System.Math.Acos(cosInclination);
        var line = Vec3.Cross(targetAngularMomentum, h);
        if (inclination < MinInclinationRadians || line.Magnitude < 1e-12 * hLength * targetAngularMomentum.Magnitude)
            return null;
        line = line.Normalized;
        // The true anomaly of the line in the orbit's own plane, measured from periapsis.
        var periapsis = TwoBody.StateFromTrueAnomaly(mu, self, 0.0).Position.Normalized;
        var quarter = Vec3.Cross(h.Normalized, periapsis);
        var nu = System.Math.Atan2(Vec3.Dot(line, quarter), Vec3.Dot(line, periapsis));
        return new RelativeNodes(
            TwoBody.StateFromTrueAnomaly(mu, self, nu).Position,
            TwoBody.StateFromTrueAnomaly(mu, self, nu + System.Math.PI).Position,
            inclination);
    }

    /// <summary>The angular momentum of an orbit at <paramref name="ut"/> (the normal of its plane).</summary>
    public static Vec3 AngularMomentum(double mu, OrbitalElements elements, double ut)
    {
        var s = TwoBody.StateFromElements(mu, elements, ut);
        return Vec3.Cross(s.Position, s.Velocity);
    }
}
