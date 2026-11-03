// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1447: the rotation of a look-at constraint (<c>ModuleAdvancedLookAtConstraint</c>, published rule, [P]): the rotator's +Z axis points from its position to the target's and its +Y axis is as near the
/// target's up as the forward direction allows (the usual look rotation of a model's own axes). Pure maths in the model's own axes; a head carries the result to its own frame.
/// </summary>
public static class LookAtRules
{
    /// <summary>The columns (the images of the x, y and z axes) of the rotation that looks along <paramref name="forward"/> with <paramref name="up"/>; false when the direction is zero. A forward parallel to up picks any perpendicular.</summary>
    public static bool TryLookRotation(Vec3 forward, Vec3 up, out Vec3 x, out Vec3 y, out Vec3 z)
    {
        z = forward.Normalized;
        x = y = Vec3.Zero;
        if (z.SqrMagnitude < 0.5)
            return false;
        var side = Vec3.Cross(up, z);
        if (side.SqrMagnitude < 1e-12)
            side = Vec3.Cross(System.Math.Abs(z.Y) < 0.9 ? Vec3.UnitY : Vec3.UnitX, z);
        x = side.Normalized;
        y = Vec3.Cross(z, x);
        return true;
    }
}
