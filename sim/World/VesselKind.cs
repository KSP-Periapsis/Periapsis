// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.World;

/// <summary>Kind of vessel (plan 071a).</summary>
public enum VesselKind
{
    /// <summary>Crewed or uncrewed spacecraft.</summary>
    Craft,

    /// <summary>Individual on EVA with jetpack and propellant (plan 071b).</summary>
    Eva,

    /// <summary>Planted flag (plan 071b).</summary>
    Flag,

    /// <summary>
    /// A launch clamp released from the craft (plan 078 Block B). Frozen at its body-fixed pose: never
    /// propagated, stepped, collided with or saved, and not a target or a vessel the player can take
    /// control of. Removed once the active vessel is far away, and never saved.
    /// </summary>
    GroundFixture,

    /// <summary>
    /// Plan 688 (docs/41): an asteroid (saved <c>type = SpaceObject</c>). It stays on rails on fixed elements, is listed by the tracking station and drawn when near, and is saved
    /// as the <c>VESSEL</c> node it was read as (<see cref="WorldVessel.SpaceObject"/>). It is not a craft: no control, no parts, no physics of its own.
    /// </summary>
    SpaceObject,
}
