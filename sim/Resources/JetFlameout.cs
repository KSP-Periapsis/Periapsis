// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Resources;

/// <summary>
/// The one rule for an air-breathing engine flaming out in thin air (plan 369, the owner's decision; the numbers are
/// <c>[H]</c> choices, not read from the original). An engine whose air thrust (its <c>velCurve · atmCurve</c> scale, capped, at
/// full throttle, as a fraction of rated thrust) falls below <see cref="FlameoutFraction"/> flames out: zero thrust, no
/// propellant and no intake air drawn, no effects. It is not a shutdown by the player: it relights by itself once the air
/// thrust is back above <see cref="RelightFraction"/> (the gap is the hysteresis, so it does not flicker at the edge).
/// Thrust, consumption (<see cref="JetThrust.EngineScale"/>), the part window, the effects (the burning set) and the messages all
/// read <see cref="Next"/> through the session's per-engine state; nothing else holds a threshold.
/// </summary>
public static class JetFlameout
{
    /// <summary>Air thrust fraction of rated below which a running engine flames out. <c>[H]</c></summary>
    public const double FlameoutFraction = 0.05;

    /// <summary>Air thrust fraction of rated at or above which a flamed-out engine relights. Above <see cref="FlameoutFraction"/>. <c>[H]</c></summary>
    public const double RelightFraction = 0.07;

    /// <summary>The state after this step: <paramref name="wasFlamedOut"/> and the air thrust fraction <paramref name="airScale"/> in, flamed out or not out.</summary>
    public static bool Next(bool wasFlamedOut, double airScale) =>
        wasFlamedOut ? airScale < RelightFraction : airScale < FlameoutFraction;
}
