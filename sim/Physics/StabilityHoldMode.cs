// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Physics;

/// <summary>
/// Stability assist hold targets: directions the craft can hold its nose toward while assist is engaged.
/// Default <c>Current</c>; reserved modes are inert until their vectors are supplied by later plans.
/// </summary>
public enum StabilityHoldMode
{
    /// <summary>Hold the current attitude when the player releases the controls (the only mode that works with or without an orbital basis).</summary>
    Current = 0,

    /// <summary>Hold prograde — the direction of velocity (speed-frame in atmosphere, orbital elsewhere).</summary>
    Prograde = 1,

    /// <summary>Hold retrograde — exactly antiparallel to prograde.</summary>
    Retrograde = 2,

    /// <summary>Hold normal — the direction perpendicular to the orbital plane, part of the orbital basis.</summary>
    Normal = 3,

    /// <summary>Hold anti-normal — exactly antiparallel to normal.</summary>
    AntiNormal = 4,

    /// <summary>Hold radial out — away from the body centre, part of the orbital basis.</summary>
    RadialOut = 5,

    /// <summary>Hold radial in — toward the body centre, exactly antiparallel to radial out.</summary>
    RadialIn = 6,

    /// <summary>
    /// Hold toward a target vessel. Reserved for plan 023c; inert until its vector is supplied.
    /// Behaves as <c>Current</c> until then.
    /// </summary>
    Target = 7,

    /// <summary>
    /// Hold away from a target vessel. Reserved for plan 023c; inert until its vector is supplied.
    /// Behaves as <c>Current</c> until then.
    /// </summary>
    AntiTarget = 8,

    /// <summary>
    /// Hold toward a manoeuvre node. Reserved for plan 023d; inert until its vector is supplied.
    /// Behaves as <c>Current</c> until then.
    /// </summary>
    Manoeuvre = 9,

    /// <summary>
    /// Hold the local vertical, away from the body's centre (plan 386). Unlike <see cref="RadialOut"/> it needs no orbital basis, so it works at rest, on a
    /// radial trajectory and on the ground: the landing aid. Selectable as a button of its own.
    /// </summary>
    Up = 10,
}
