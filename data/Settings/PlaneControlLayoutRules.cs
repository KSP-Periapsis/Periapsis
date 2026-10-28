// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;

namespace Periapsis.Data.Settings;

/// <summary>
/// The plane control layout (plan 360, reworked by plan 708). A rocket keeps A/D as yaw and Q/E as roll; a plane (see <see cref="IsPlane"/>) swaps the two, so A/D roll and Q/E yaw.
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
    /// Plan 708 (owner): true when the vessel type is Plane; every other type (or none) is a rocket. The parts never decide. The launch site gives the type
    /// (runway = Plane, any other site = Ship) and the player may change it later.
    /// </summary>
    public static bool IsPlane(string? givenType) => string.Equals(givenType, PlaneType, System.StringComparison.Ordinal);

    /// <summary>True when yaw and roll swap their keys for this craft.</summary>
    public static bool ShouldSwap(int mode, bool isPlane) => Clamp(mode) switch
    {
        Always => true,
        Never => false,
        _ => isPlane,
    };
}
