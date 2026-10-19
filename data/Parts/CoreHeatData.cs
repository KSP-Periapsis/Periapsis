// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// The core of a drill or ore processor (plan 394, docs/25 §2 and §4.2): the temperature its core heats toward while it runs
/// (<c>CoreTempGoal</c>: 500 K on the drills, 1000 K on the ore processors) and the temperature above which it shuts down
/// (<c>CoreShutdownTemp</c>: 1000 K on the drills, 4000 K and 1500 K on the two processors).
/// </summary>
public readonly record struct CoreHeatSpec(double GoalKelvin, double ShutdownKelvin);

/// <summary>Reads <c>ModuleCoreHeat</c> from part definitions (plan 394).</summary>
public static class CoreHeatData
{
    public const string ModuleName = "ModuleCoreHeat";

    /// <summary>The core of a part: its first <c>ModuleCoreHeat</c> that names a positive <c>CoreTempGoal</c>, or null when it has none.</summary>
    public static CoreHeatSpec? ReadPart(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0].Trim(), ModuleName, StringComparison.Ordinal))
                continue;
            var goal = node.GetValues("CoreTempGoal");
            if (goal.Count == 0 || !TryDouble(goal[0], out var g) || g <= 0)
                continue;
            var shutdown = node.GetValues("CoreShutdownTemp");
            var s = shutdown.Count > 0 && TryDouble(shutdown[0], out var sd) && sd > g ? sd : double.PositiveInfinity;
            return new CoreHeatSpec(g, s);
        }
        return null;
    }

    private static bool TryDouble(string text, out double value) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
        && !double.IsNaN(value) && !double.IsInfinity(value);
}
