// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Vessel;

/// <summary>
/// The one rule for the attitude a craft starts a surface spawn with (plan 088).
/// <para>
/// A craft is built standing on its tail: assembly +Y (body +Z) is its nose in the VAB and its roof in the
/// SPH. Neither building changes that axis, so "which way is up for this craft" cannot be read off the
/// building. The rule is: up is body +Z unless the wheels, gear or legs say otherwise (<c>craftDownBody</c>),
/// and forward is the way the craft rolls (body +Z projected off up, else body -Y projected off up, the
/// same rule the wheels' rolling direction uses). The attitude then maps craft up to radial-out and craft
/// forward to the strip direction projected level.
/// </para>
/// </summary>
public static class SurfaceSpawnAttitude
{
    /// <summary>
    /// Plan 330: the body-frame direction the pad attitude keeps body +Y near, south (-Z, the polar axis pointing north), not north as before. The pilot's right is
    /// <c>nose x up</c>, which is body -X, and <c>LookRotation(radialOut, north)</c> put body +X east, so a rocket on the pad had its right to the west: the HUD
    /// heading read 270 and D tipped it west. With the hint south, body +X is west, the pilot's right is east, D tips the nose east and the heading reads 090.
    /// </summary>
    public static readonly Vec3 PadUpHint = new(0, 0, -1);

    /// <summary>
    /// Attitude (body to inertial) for a surface spawn.
    /// </summary>
    /// <param name="radialOut">Local up at the spawn point (need not be normalised).</param>
    /// <param name="stripDirection">
    /// Direction to face along, or null for the pad (nose radial-out, exactly
    /// <c>FlightControls.LookRotation(radialOut, +Z)</c>). Any radial component is projected out.
    /// </param>
    /// <param name="craftDownBody">
    /// The craft's own down in the body frame, or null to use body -Z (so body +Z is up).
    /// </param>
    public static Quat Compute(Vec3 radialOut, Vec3? stripDirection, Vec3? craftDownBody)
    {
        if (stripDirection is not { } strip)
            return FlightControls.LookRotation(radialOut, PadUpHint);

        var up = radialOut.Normalized;
        var stripLevel = strip - up * Vec3.Dot(strip, up);
        if (stripLevel.SqrMagnitude < 1e-12)
            return FlightControls.LookRotation(radialOut, PadUpHint);

        var (craftForward, craftUp) = CraftFrame(craftDownBody);
        return FlightControls.LookRotation(stripLevel, up)
               * FlightControls.LookRotation(craftForward, craftUp).Inverse;
    }

    /// <summary>
    /// The craft's own forward and up in the body frame, orthonormal. Up is the opposite of
    /// <paramref name="craftDownBody"/> (body +Z when null); forward is body +Z projected off up, or body
    /// -Y projected off up when that is degenerate.
    /// </summary>
    public static (Vec3 Forward, Vec3 Up) CraftFrame(Vec3? craftDownBody)
    {
        var up = craftDownBody is { } d && d.SqrMagnitude > 1e-12 ? -d.Normalized : Vec3.UnitZ;
        var forward = Vec3.UnitZ - up * Vec3.Dot(Vec3.UnitZ, up);
        if (forward.SqrMagnitude < 0.01)
            forward = -Vec3.UnitY - up * Vec3.Dot(-Vec3.UnitY, up);
        return (forward.Normalized, up);
    }
}
