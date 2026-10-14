// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Bodies;

/// <summary>
/// Orbital elements defining a celestial body's orbit around its parent (docs/09 §1.2).
/// Wraps <see cref="OrbitalElements"/> for body ephemeris use.
/// Root bodies (no parent) have no ephemeris.
/// </summary>
public readonly record struct BodyEphemeris(OrbitalElements Elements);
