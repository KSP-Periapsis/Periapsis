// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Numerically integrated vessel state about a dominant attractor (docs/09 §2.4 PHYSICS mode).
/// Position/velocity are relative to the dominant body centre (same convention as rails/SOI).
/// </summary>
public readonly record struct PhysicsState(
    int DominantBodyId,
    Vec3 Position,
    Vec3 Velocity,
    double UniversalTime,
    double Mass = 1.0)
{
    public StateVector RelativeState => new(Position, Velocity);

    /// <summary>Build physics state from on-rails elements at the vessel UT.</summary>
    public static PhysicsState FromRails(RailsVessel vessel, double muDominant, double mass = 1.0)
    {
        Guard.ThrowIfNull(vessel);
        if (mass <= 0)
            throw new ArgumentOutOfRangeException(nameof(mass), "Mass must be positive.");
        var rel = vessel.RelativeState(muDominant);
        return new PhysicsState(
            vessel.DominantBodyId,
            rel.Position,
            rel.Velocity,
            vessel.UniversalTime,
            mass);
    }

    /// <summary>Re-elementise to rails about the current dominant μ (continuous r,v).</summary>
    public RailsVessel ToRails(double muDominant, string? name = null)
    {
        var elements = TwoBody.ElementsFromState(
            muDominant,
            RelativeState,
            epoch: UniversalTime,
            bodyRefId: DominantBodyId);
        return new RailsVessel(DominantBodyId, elements, UniversalTime, name);
    }
}
