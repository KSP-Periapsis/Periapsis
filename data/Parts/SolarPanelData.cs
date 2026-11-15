// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;

namespace Periapsis.Data.Parts;

/// <summary>
/// Solar generator data read from <c>ModuleDeployableSolarPanel</c> and <c>ModuleSolarPanel</c>.
/// Follows the corpus-validated pattern of <see cref="ReactionWheelData"/>:
/// <list type="bullet">
/// <item>Module name constant (not hardcoded per-part).</item>
/// <item><c>MODULE { ... }&gt;</c> filter on <c>SourceNode.Nodes</c>.</item>
/// <item>Reads real config key names.</item>
/// <item><c>BuildByPartName</c> + <c>SumGeneration</c> two-function shape.</item>
/// <item>Null safety: returns empty when the catalogue is unknown.</item>
/// </list>
/// <para>
/// Stock keys read:
/// <list type="bullet">
/// <item><c>chargeRate</c> — EC/sec produced per unit of sun-facing area (flat panel) or per
///   sun-track unit (deployable with <c>isTracking = true</c>).</item>
/// <item><c>isTracking</c> — presence implies sun-tracking (deployable panels default true).</item>
/// </list>
/// Mod panels are accepted if they carry the module and <c>chargeRate</c> keys, but not
/// validated against real .cfg instances.
/// </para>
/// </summary>
public static class SolarPanelData
{
    public const string ModuleNodeName = "MODULE";
    public const string ModuleNameDeployable = "ModuleDeployableSolarPanel";
    public const string ModuleNameFixed = "ModuleSolarPanel";
    public const string KeyChargeRate = "chargeRate";
    public const string KeyIsTracking = "isTracking";
    public const string KeyDeployNormal = "deployNormal";
    public const string KeyAnimationName = "animationName";
    public const string KeyRetractable = "retractable";

    /// <summary>
    /// Build-by-part-name join used by the simulation session.
    /// Null safety: returns empty when <paramref name="parts"/> is null or empty.
    /// </summary>
    public static IReadOnlyDictionary<string, SolarPanelEntry> BuildByPartName(
        IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);

        var dict = new Dictionary<string, SolarPanelEntry>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            if (TryReadPart(part, out var entry))
                dict[part.JoinKey] = entry;
        }
        return dict;
    }

    /// <summary>
    /// Pooled generation (EC/sec) for the given vessel parts.
    /// Zero when no panels are present, or when the join is unavailable.
    /// </summary>
    public static double SumGeneration(
        IReadOnlyDictionary<string, SolarPanelEntry> byPartName,
        IEnumerable<string> partNames)
    {
        Guard.ThrowIfNull(byPartName);
        Guard.ThrowIfNull(partNames);

        double total = 0;
        foreach (var name in partNames)
        {
            if (name is null || !byPartName.TryGetValue(name, out var entry))
                continue;
            total += entry.GenerationRate;
        }
        return total;
    }

    /// <summary>The solar panel data of one definition (plan 1390: of a definition bound to a part switch subtype); false when it has no panel module.</summary>
    public static bool TryRead(PartDefinition part, out SolarPanelEntry entry) => TryReadPart(part, out entry);

    internal static bool TryReadPart(
        PartDefinition part,
        out SolarPanelEntry entry)
    {
        entry = default;

        double rate = 0;
        bool isDeployable = false;
        bool isTracking = false;
        bool isRetractable = false;
        bool found = false;

        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, ModuleNodeName, StringComparison.Ordinal))
                continue;

            var names = node.GetValues("name");
            if (names.Count == 0)
                continue;

            var moduleName = names[0];
            if (!string.Equals(moduleName, ModuleNameDeployable, StringComparison.Ordinal)
                && !string.Equals(moduleName, ModuleNameFixed, StringComparison.Ordinal))
                continue;

            found = true;
            // A static panel can carry the deployable module with nothing to animate (plan 072c;
            // evidence in PartStagingEligibility.AnimationNameKey): only a block that names an
            // animation actually deploys. Without this a fixed panel got a Deploy button and
            // generated nothing until "deployed".
            isDeployable = string.Equals(moduleName, ModuleNameDeployable, StringComparison.Ordinal)
                && node.GetValues(KeyAnimationName).Count > 0;

            var rateVals = node.GetValues(KeyChargeRate);
            if (rateVals.Count > 0
                && double.TryParse(rateVals[0],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out var r))
                rate += r;

            if (isDeployable)
            {
                var trackVals = node.GetValues(KeyIsTracking);
                if (trackVals.Count > 0
                    && string.Equals(trackVals[0], "false", StringComparison.OrdinalIgnoreCase))
                    isTracking = false; // explicit false
                else
                    isTracking = true; // default for deployable: tracking on (plan 076: fixed inversion)
            }

            // retractable = false marks a deployable panel that cannot be folded back once opened
            // (owner, 2026-10-05). Absent means it retracts. Was read from deployNormal, which made
            // every stock panel expand-only.
            if (isDeployable)
            {
                var retractVals = node.GetValues(KeyRetractable);
                isRetractable = !(retractVals.Count > 0
                    && string.Equals(retractVals[0].Trim(), "false", StringComparison.OrdinalIgnoreCase));
            }
        }

        if (!found || rate <= 0)
            return false;

        entry = new SolarPanelEntry(rate, isDeployable, isTracking, isRetractable);
        return true;
    }
}

/// <summary>
/// Per-part solar generator specification, read from <c>ModuleDeployableSolarPanel</c> or
/// <c>ModuleSolarPanel</c>. Joined against the vessel's part names at step time in
/// <see cref="Sim.Resources.ElectricalSystem"/>.
/// </summary>
public readonly record struct SolarPanelEntry(
    /// <summary>EC generated per second when fully sun-facing (EC/sec).</summary>
    double GenerationRate,
    /// <summary>True when the panel may be retracted (deployable).</summary>
    bool IsDeployable,
    /// <summary>True when the panel tracks the sun (deployable panels default to true).</summary>
    bool IsTracking,
    /// <summary>True when the panel has a retractable stow state.</summary>
    bool IsRetractable,
    /// <summary>Plan 1397: forwards of a curved panel's transforms in the model frame (<see cref="PanelTransformFan"/>); the output is the mean of the sun cosines over them. Null for every other panel.</summary>
    IReadOnlyList<(double X, double Y, double Z)>? PanelForwards = null,
    /// <summary>Plan 1695: the nine points of the sun-catching surface (the module's raycast transform, a 3 by 3 grid) in the model frame, at the tracking angle 0; null when the part names none (<see cref="SunCatcherSurface"/>).</summary>
    IReadOnlyList<(double X, double Y, double Z)>? SunSamples = null,
    /// <summary>Plan 1695: the tracking pivot's origin in the model frame, or null (the shade then turns the surface about its own centre).</summary>
    (double X, double Y, double Z)? PivotPoint = null);
