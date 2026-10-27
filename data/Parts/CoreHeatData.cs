// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Sim.Curves;

namespace Periapsis.Data.Parts;

/// <summary>
/// The core of a drill, ore processor or RTG (plans 394 and 687, docs/25 §10 and §12.1), every key read from the part's <c>ModuleCoreHeat</c>.
/// </summary>
/// <param name="GoalKelvin"><c>CoreTempGoal</c>: 500 K on the drills, 1000 K on the ore processors, 350 K on the RTG.</param>
/// <param name="ShutdownKelvin"><c>CoreShutdownTemp</c> (infinity when absent or not above the goal).</param>
/// <param name="CoreToPartRatio"><c>CoreToPartRatio</c> (0.1 on all five parts): the share of the core-to-part coupling that is open [H].</param>
/// <param name="CoreEnergyMultiplier"><c>CoreEnergyMultiplier</c> (0.1; 0.01 on the RTG): scales the passive energy curve [H].</param>
/// <param name="MaxCoolantKw"><c>MaxCoolant</c> (0 on the RTG, 50 to 200 elsewhere): the most heat radiators may take from this core, in kW [H].</param>
/// <param name="MassTonnes">The part's <c>mass</c> (t), the core's heat capacity with <c>standardSpecificHeatCapacity</c> [H].</param>
/// <param name="TemperatureModifier">The heat curve of the part's running modules (core kelvin to watts; docs/25 §12.3), or null (the RTG).</param>
/// <param name="PassiveEnergy">The <c>PassiveEnergy</c> curve inside <c>ModuleCoreHeat</c> (core kelvin to watts before the multiplier; the RTG only), or null.</param>
public readonly record struct CoreHeatSpec(
    double GoalKelvin,
    double ShutdownKelvin,
    double CoreToPartRatio = 0.1,
    double CoreEnergyMultiplier = 0.1,
    double MaxCoolantKw = double.PositiveInfinity,
    double MassTonnes = 1.0,
    IReadOnlyList<Keyframe>? TemperatureModifier = null,
    IReadOnlyList<Keyframe>? PassiveEnergy = null);

/// <summary>Reads <c>ModuleCoreHeat</c> from part definitions (plans 394 and 687).</summary>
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
            return new CoreHeatSpec(
                g, s,
                Read(node, "CoreToPartRatio", 0.1),
                Read(node, "CoreEnergyMultiplier", 0.1),
                node.GetValues("MaxCoolant").Count > 0 ? Math.Max(Read(node, "MaxCoolant", 0.0), 0.0) : double.PositiveInfinity,
                part.MassTonnes is { } m && m > 0 ? m : 1.0,
                ReadModuleCurve(part, "TemperatureModifier"),
                ReadCurve(node, "PassiveEnergy"));
        }
        return null;
    }

    private static double Read(ConfigNode node, string key, double fallback)
    {
        var values = node.GetValues(key);
        return values.Count > 0 && TryDouble(values[0], out var v) ? v : fallback;
    }

    private static IReadOnlyList<Keyframe>? ReadCurve(ConfigNode owner, string childName)
    {
        foreach (var child in owner.Nodes)
        {
            if (!string.Equals(child.Name, childName, StringComparison.Ordinal))
                continue;
            var keys = CurveNode.Parse(child);
            return keys.Count > 0 ? keys : null;
        }
        return null;
    }

    /// <summary>The first curve of that name in any module of the part (every module of a part carries the same one, docs/25 §12.3).</summary>
    private static IReadOnlyList<Keyframe>? ReadModuleCurve(PartDefinition part, string childName)
    {
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            if (ReadCurve(node, childName) is { } curve)
                return curve;
        }
        return null;
    }

    private static bool TryDouble(string text, out double value) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
        && !double.IsNaN(value) && !double.IsInfinity(value);
}
