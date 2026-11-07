// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Physics;

/// <summary>
/// Which stability-assist hold modes a craft's assist service level opens (owner observation of the original, 2026-11-03):
/// (public wiki, Pilot page): level 0 holds the attitude only, 1 adds prograde and retrograde, 2 adds normal, anti-normal, radial in and radial out,
/// 3 adds target, anti-target and the manoeuvre mode; 4 and 5 add nothing. The local-vertical hold (<see cref="StabilityHoldMode.Up"/>, our landing aid) is not an original mode; the owner put it behind the same level as the manoeuvre hold (plan 1545).
/// </summary>
public static class SasModeLevels
{
    /// <summary>The highest service level.</summary>
    public const int MaxLevel = 3;

    /// <summary>The lowest service level that opens <paramref name="mode"/>.</summary>
    public static int RequiredLevel(StabilityHoldMode mode) => mode switch
    {
        StabilityHoldMode.Current => 0,
        StabilityHoldMode.Prograde or StabilityHoldMode.Retrograde => 1,
        StabilityHoldMode.Manoeuvre or StabilityHoldMode.Target or StabilityHoldMode.AntiTarget or StabilityHoldMode.Up => 3,
        _ => 2,
    };

    /// <summary>True when a craft of service level <paramref name="level"/> may hold <paramref name="mode"/>.</summary>
    public static bool Allows(int level, StabilityHoldMode mode) => level >= RequiredLevel(mode);
}
