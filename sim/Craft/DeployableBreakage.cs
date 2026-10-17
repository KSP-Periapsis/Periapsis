// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Extended panels, antennas and radiators are fragile (plan 332): the rules for when they break and for the colliders they carry while deployed.
/// A deployable module (<c>ModuleDeployableSolarPanel</c>, <c>ModuleDeployableAntenna</c>, <c>ModuleDeployableRadiator</c>) names its
/// tolerance in <c>impactResistance</c> (every stock panel that has one says 2). Two uses of that one number, both <c>[H]</c> because the config gives
/// the number and not the unit: while extended the part breaks off in air whose dynamic pressure is above it in kilopascals (about 57 m/s at sea level for 2),
/// and it breaks off a hit that closes faster than it in metres per second (a fast walk). Retracted, it is an ordinary part (<c>impactResistanceRetracted</c> is
/// not read). A module with no <c>impactResistance</c> key, or with <c>isBreakable = false</c> (the two stock static panels), never breaks.
/// </summary>
public static class DeployableBreakage
{
    /// <summary>The config key that holds the tolerance.</summary>
    public const string ResistanceKey = "impactResistance";

    /// <summary>
    /// A part counts as extended (breakable, and wearing its extended collider) from this fraction toward extended. A panel that has hardly begun to open
    /// is still folded against the hull.
    /// </summary>
    public const double ExtendedFraction = 0.05;

    /// <summary>The most spheres one deployed part's collider is built from.</summary>
    public const int MaxCoverSpheres = 16;

    /// <summary>The smallest radius of a cover sphere, metres: a thin plate is covered by spheres no thinner than this.</summary>
    public const double MinCoverRadiusMetres = 0.25;

    private static readonly string[] Modules =
    {
        "ModuleDeployableSolarPanel",
        "ModuleDeployableAntenna",
        "ModuleDeployableRadiator",
    };

    /// <summary>
    /// The tolerance a deployable part carries (<c>impactResistance</c> of its deployable module with an animation), or null when the part has none, so it never breaks.
    /// </summary>
    public static double? ResistanceOf(PartDefinition definition)
    {
        Guard.ThrowIfNull(definition);
        foreach (var node in definition.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0 || node.GetValues("animationName").Count == 0)
                continue;
            var moduleName = names[0].Trim();
            if (Array.IndexOf(Modules, moduleName) < 0)
                continue;
            if (node.GetValues("isBreakable") is { Count: > 0 } breakable && string.Equals(breakable[0].Trim(), "false", StringComparison.OrdinalIgnoreCase))
                continue; // a panel the config says cannot break
            var values = node.GetValues(ResistanceKey);
            if (values.Count > 0 && double.TryParse(values[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var resistance) && resistance > 0)
                return resistance;
        }
        return null;
    }

    /// <summary>True when the part counts as extended at this deploy state.</summary>
    public static bool IsExtended(DeployState state) => state.FractionTowardExtended >= ExtendedFraction;

    /// <summary>True when air at <paramref name="dynamicPressureKPa"/> tears an extended part with this tolerance off.</summary>
    public static bool BrokenByAir(double resistance, double dynamicPressureKPa) => dynamicPressureKPa > resistance;

    /// <summary>The closing speed (m/s) an extended part with this tolerance survives; the impact cascade tests it against the part's crash tolerance.</summary>
    public static double ImpactToleranceMetresPerSecond(double resistance) => resistance;

    /// <summary>
    /// The spheres that cover a deployed part's box: the box's long and middle sides tiled with spheres no smaller than <see cref="MinCoverRadiusMetres"/>
    /// (a thin plate gets a row, or a few rows, of fat spheres), at most <see cref="MaxCoverSpheres"/>. Centres are offsets from the box centre in the box's own axes
    /// (x, y, z of <paramref name="extent"/>, the full size along each).
    /// </summary>
    /// <param name="extent">Full size of the box along its three axes, metres.</param>
    /// <returns>(offset from the box centre, radius) pairs; empty for a box with no size.</returns>
    public static IReadOnlyList<(Vec3 Offset, double Radius)> CoverSpheres(Vec3 extent)
    {
        var size = new[] { System.Math.Abs(extent.X), System.Math.Abs(extent.Y), System.Math.Abs(extent.Z) };
        if (size[0] <= 1e-6 && size[1] <= 1e-6 && size[2] <= 1e-6)
            return Array.Empty<(Vec3, double)>();

        // Axis order: long, middle, short.
        var order = new[] { 0, 1, 2 };
        Array.Sort(order, (a, b) => size[b].CompareTo(size[a]));
        var longSide = size[order[0]];
        var middleSide = size[order[1]];
        var shortSide = size[order[2]];

        var radius = System.Math.Max(MinCoverRadiusMetres, shortSide * 0.5);
        int alongLong, alongMiddle;
        while (true)
        {
            alongLong = System.Math.Max(1, (int)System.Math.Ceiling(longSide / (radius * 1.6)));
            alongMiddle = System.Math.Max(1, (int)System.Math.Ceiling(middleSide / (radius * 1.6)));
            if (alongLong * alongMiddle <= MaxCoverSpheres)
                break;
            radius *= 1.15;
        }

        var spheres = new List<(Vec3, double)>(alongLong * alongMiddle);
        for (var i = 0; i < alongLong; i++)
        {
            var l = (i + 0.5) / alongLong - 0.5;
            for (var j = 0; j < alongMiddle; j++)
            {
                var m = (j + 0.5) / alongMiddle - 0.5;
                var offset = new double[3];
                offset[order[0]] = l * longSide;
                offset[order[1]] = m * middleSide;
                offset[order[2]] = 0.0;
                spheres.Add((new Vec3(offset[0], offset[1], offset[2]), radius));
            }
        }
        return spheres;
    }
}
