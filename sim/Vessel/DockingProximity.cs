// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Vessel;

/// <summary>
/// Synthetic docking proximity gate (design thresholds — <b>not</b> stock-claimed).
/// Distance and relative-speed checks use inclusive ≤.
/// </summary>
public readonly record struct DockingProximityResult(
    double Distance,
    double RelSpeed,
    bool WithinDistance,
    bool WithinSpeed,
    bool CanDock);

/// <summary>Point-mass docking proximity helper.</summary>
public static class DockingProximity
{
    /// <summary>
    /// Evaluate two states in the same frame.
    /// <c>CanDock = (distance ≤ maxDistance) && (relSpeed ≤ maxRelSpeed)</c>.
    /// </summary>
    public static DockingProximityResult Evaluate(
        Vec3 position1,
        Vec3 velocity1,
        Vec3 position2,
        Vec3 velocity2,
        double maxDistance,
        double maxRelSpeed)
    {
        if (maxDistance < 0)
            throw new ArgumentOutOfRangeException(nameof(maxDistance));
        if (maxRelSpeed < 0)
            throw new ArgumentOutOfRangeException(nameof(maxRelSpeed));

        var distance = (position2 - position1).Magnitude;
        var relSpeed = (velocity2 - velocity1).Magnitude;
        var withinD = distance <= maxDistance;
        var withinV = relSpeed <= maxRelSpeed;
        return new DockingProximityResult(distance, relSpeed, withinD, withinV, withinD && withinV);
    }

    /// <summary>
    /// Two on-rails vessels about the same dominant body; states sampled at each vessel's UT
    /// (caller should align UT if needed).
    /// </summary>
    public static DockingProximityResult Evaluate(
        RailsVessel vessel1,
        RailsVessel vessel2,
        double mu,
        double maxDistance,
        double maxRelSpeed)
    {
        Guard.ThrowIfNull(vessel1);
        Guard.ThrowIfNull(vessel2);
        if (vessel1.DominantBodyId != vessel2.DominantBodyId)
            throw new InvalidOperationException("DockingProximity requires the same dominant body.");

        var s1 = vessel1.RelativeState(mu);
        var s2 = vessel2.RelativeState(mu);
        return Evaluate(s1.Position, s1.Velocity, s2.Position, s2.Velocity, maxDistance, maxRelSpeed);
    }

    /// <summary>Evaluate two state vectors about a shared frame.</summary>
    public static DockingProximityResult Evaluate(
        StateVector state1,
        StateVector state2,
        double maxDistance,
        double maxRelSpeed) =>
        Evaluate(state1.Position, state1.Velocity, state2.Position, state2.Velocity, maxDistance, maxRelSpeed);
}
