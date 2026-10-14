// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Aero;

/// <summary>
/// Point-mass drag (docs/09 §2.6 dimensional skeleton only).
/// <c>F_d = −½ ρ |v_rel|² C_d A v̂_rel</c>, <c>a_d = F_d / m</c>.
/// <c>v_rel</c> is velocity relative to the body centre (no atmosphere co-rotation).
/// </summary>
public static class DragForce
{
    /// <summary>
    /// Drag acceleration in the same frame as <paramref name="velocityRelativeToBody"/>.
    /// </summary>
    public static Vec3 Acceleration(
        Vec3 positionRelativeToBody,
        Vec3 velocityRelativeToBody,
        double mass,
        AtmosphereSource atmosphere,
        AeroProfile profile)
    {
        if (mass <= 0)
            throw new ArgumentOutOfRangeException(nameof(mass));

        var h = atmosphere.Altitude(positionRelativeToBody.Magnitude);
        var rho = atmosphere.SampleAltitude(h).Density;
        if (rho <= 0 || profile.ReferenceArea == 0 || profile.DragCoefficient == 0)
            return Vec3.Zero;

        var speed = velocityRelativeToBody.Magnitude;
        if (speed == 0)
            return Vec3.Zero;

        // F = −½ ρ v² Cd A v̂  →  a = F/m
        var factor = -0.5 * rho * speed * profile.DragCoefficient * profile.ReferenceArea / mass;
        return velocityRelativeToBody * factor; // (speed * v̂) * (−½ ρ Cd A / m) but v = speed*v̂ so factor*v works with factor = −½ρ speed Cd A / m
    }
}
