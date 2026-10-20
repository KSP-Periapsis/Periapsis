// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Craft;

/// <summary>What a part that can be broken is, which sets the engineer level that repairs it.</summary>
public enum BreakableKind
{
    /// <summary>Not breakable in this way.</summary>
    None,

    /// <summary>A landing leg (<see cref="WheelKind.Leg"/>); an engineer of level 2 repairs it.</summary>
    Leg,

    /// <summary>A wheel or gear (any other wheel module); an engineer of level 3 repairs it.</summary>
    Wheel,

    /// <summary>A deployable solar panel; an engineer of level 5 repairs it (an owner design choice, not the original's; level 4 until plan 433).</summary>
    Panel,

    /// <summary>A deployable antenna; an engineer of level 4 repairs it (an owner design choice, plan 433; the original tears it off whole).</summary>
    Antenna,

    /// <summary>A deployable radiator (cooling panel); an engineer of level 4 repairs it (an owner design choice, plan 433).</summary>
    Radiator,
}

/// <summary>
/// Plan 430: when a landing leg or wheel breaks from the load it carries. The limits are the part config's <c>ModuleWheelDamage</c> values
/// (<see cref="WheelSpec.StressLimitKilonewtons"/>, <see cref="WheelSpec.ImpactLimitKilonewtons"/>); the config gives the numbers and not the unit, so
/// that they are kilonewtons of the load on one wheel is <c>[H]</c>. Two rules, both <c>[H]</c> as to the time constants: a load above the stress limit
/// that lasts <see cref="StressSustainSeconds"/> breaks the part, and a load above the impact limit within <see cref="TouchdownWindowSeconds"/> of the wheel
/// first touching the ground breaks it at once (a hard landing). The config has no overheat or motor-burnout key (census over the install), so nothing
/// breaks from heat or from a motor, and that is an open owner observation.
/// </summary>
public static class PartBreakage
{
    /// <summary>[H] How long a load above the stress limit must last to break the part, seconds (a spike is the impact rule's business).</summary>
    public const double StressSustainSeconds = 0.5;

    /// <summary>[H] How long after first touching the ground a wheel's load counts as a landing's impact, seconds.</summary>
    public const double TouchdownWindowSeconds = 1.0;

    /// <summary>True when this load is over the part's impact limit; false for a part with no limit.</summary>
    public static bool ImpactBreaks(WheelSpec spec, double loadKilonewtons) =>
        spec.ImpactLimitKilonewtons is { } limit && loadKilonewtons > limit;

    /// <summary>
    /// Advances one wheel's overload timer and says whether it breaks. <paramref name="overloadSeconds"/> is how long the load has been over the stress
    /// limit so far; <paramref name="secondsSinceTouchdown"/> is how long the wheel has been in contact (a negative value or a large one means no landing now).
    /// </summary>
    public static bool Advance(WheelSpec spec, double loadKilonewtons, double secondsSinceTouchdown, double dt, ref double overloadSeconds)
    {
        if (spec.StressLimitKilonewtons is { } stress && loadKilonewtons > stress)
            overloadSeconds += dt;
        else
            overloadSeconds = 0.0;
        if (overloadSeconds >= StressSustainSeconds)
            return true;
        return secondsSinceTouchdown >= 0.0 && secondsSinceTouchdown <= TouchdownWindowSeconds && ImpactBreaks(spec, loadKilonewtons);
    }
}
