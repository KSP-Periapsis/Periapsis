// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;

namespace Periapsis.Data.Settings;

/// <summary>
/// The plane control layout (plan 360). A rocket keeps A/D as yaw and Q/E as roll; a plane (see <see cref="IsPlane"/>) swaps the two, so A/D roll and Q/E yaw.
/// The swap is of the actions' meaning, not of keys: the key bound to "yaw left" rolls left in a plane, so rebinding keeps working.
/// </summary>
public static class PlaneControlLayoutRules
{
    /// <summary>Never swap: A/D yaw and Q/E roll for every craft.</summary>
    public const int Never = 0;

    /// <summary>Swap for planes only (the default).</summary>
    public const int PlanesOnly = 1;

    /// <summary>Swap for every craft.</summary>
    public const int Always = 2;

    /// <summary>The labels of the three modes, by value.</summary>
    public static IReadOnlyList<string> Names { get; } = new[] { "Never", "Planes only", "Always" };

    /// <summary>The mode clamped into range; anything else is the default (planes only).</summary>
    public static int Clamp(int mode) => mode is >= Never and <= Always ? mode : PlanesOnly;

    /// <summary>The vessel type name that makes a craft a plane.</summary>
    public const string PlaneType = "Plane";

    /// <summary>
    /// True when the craft is a plane: its vessel type is Plane (that always wins); otherwise it has an air-breathing jet engine (turbofan or turbojet) and no powered rover wheels
    /// (a <c>ModuleWheelMotor</c> wheel, such as the rover wheels; unpowered landing gear does not count), which put a jet-driven rover back on the normal layout.
    /// </summary>
    /// <param name="givenType">The canonical type the craft was given, or null when it has none.</param>
    /// <param name="hasJetEngine">The craft has an engine that breathes intake air.</param>
    /// <param name="hasPoweredWheels">The craft has a wheel with a drive motor.</param>
    public static bool IsPlane(string? givenType, bool hasJetEngine, bool hasPoweredWheels) =>
        string.Equals(givenType, PlaneType, System.StringComparison.Ordinal) || (hasJetEngine && !hasPoweredWheels);

    /// <summary>
    /// Plan 704 (owner): the same decision when the launch site is known. The parts cannot say plane or rocket (an SSTO plane carries rocket engines, a rocket may carry landing gear), so
    /// the site does: vessel type Plane always wins; otherwise a craft launched from a runway is a plane and one launched from a pad a rocket. With no site (an old save) the parts decide as in
    /// the three-argument overload.
    /// </summary>
    /// <param name="launchedFromRunway">True for a runway launch, false for a pad (or other surface site), null when unknown.</param>
    public static bool IsPlane(string? givenType, bool hasJetEngine, bool hasPoweredWheels, bool? launchedFromRunway) =>
        string.Equals(givenType, PlaneType, System.StringComparison.Ordinal) || (launchedFromRunway ?? IsPlane(givenType, hasJetEngine, hasPoweredWheels));

    /// <summary>True when yaw and roll swap their keys for this craft.</summary>
    public static bool ShouldSwap(int mode, bool isPlane) => Clamp(mode) switch
    {
        Always => true,
        Never => false,
        _ => isPlane,
    };
}
