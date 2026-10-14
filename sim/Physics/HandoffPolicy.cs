// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Physics;

/// <summary>
/// Synthetic design constants for rails ↔ physics handoff (docs/09 §2.4).
/// <b>Not</b> claimed to match any reference game thresholds.
/// </summary>
/// <param name="PhysicsToRailsMaxExtraAccel">
/// Max \|a_extra\| (m/s²) to treat as coasting for physics→rails.
/// </param>
/// <param name="CoastStepsRequired">
/// Consecutive physics steps with \|a_extra\| below the max before rails is allowed.
/// </param>
/// <param name="MinAltitudeForRails">
/// Minimum \|r\| − R (m) when body radius is known; ignored if radius absent.
/// </param>
public readonly record struct HandoffPolicy(
    double PhysicsToRailsMaxExtraAccel,
    int CoastStepsRequired,
    double MinAltitudeForRails)
{
    /// <summary>Default synthetic policy (tune in tests as needed).</summary>
    public static HandoffPolicy Default { get; } = new(
        PhysicsToRailsMaxExtraAccel: 1e-6,
        CoastStepsRequired: 1,
        MinAltitudeForRails: 0.0);

    public bool IsCoasting(double extraAccelMagnitude) =>
        extraAccelMagnitude <= PhysicsToRailsMaxExtraAccel;
}
