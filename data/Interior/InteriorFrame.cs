// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Numerics;

namespace Periapsis.Data.Interior;

/// <summary>
/// How an internal space sits in its part (plan 403, docs/32 section 4): <b>[P]</b>, measured, not stated by any file (the part's <c>INTERNAL</c> block carries only a name). The room's
/// axes have its long axis along z (the seat looks along -z in the cockpit) and up along +y (the seat below the eye); a part's axes have the long axis along y with the nose at +y, and a
/// plane's top at -z. Of the 24 axis-aligned turns, this one fits the rooms' shells inside the parts' hulls best over the 23 crewed parts with an interior
/// (<c>InternalFrame403Tests</c>): <c>(x, y, z)</c> to <c>(-x, -z, -y)</c>, a quarter turn about x then a half turn about y. The room's -z is the part's +y, the room's up is the part's -z.
/// </summary>
public static class InteriorFrame
{
    /// <summary>The room's axes to the part's, as a quaternion x y z w: (0, sin 45, -sin 45, 0).</summary>
    public static readonly Quaternion InteriorToPart = new Quaternion(0f, 0.70710678f, -0.70710678f, 0f);
}
