// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Aero;

/// <summary>
/// Drag cubes of robotic hinges and pistons (plan 396). Their cubes are labelled <c>0</c>, <c>50</c> and <c>100</c>: the servo's
/// position as a percentage of its hard travel (<c>hardMinMaxLimits</c>). <c>[P]</c>: the labels' shapes follow the travel in
/// the shipped data (a piston's cube grows 0.76 to 1.19 m<sup>2</sup> in its extension axis; a hinge's <c>50</c> cube is the
/// right-angle fold, 2.09 m square extent). The sim does not move servos, so a servo flies the position its definition starts at.
/// </summary>
public static class ServoDragCubes
{
    private const string HingeModule = "ModuleRoboticServoHinge", PistonModule = "ModuleRoboticServoPiston";

    /// <summary>Servo cube labels (byte-matched data literals from <c>PartDatabase.cfg</c>).</summary>
    public const string Low = "0", Mid = "50", High = "100";

    /// <summary>
    /// The servo's launch position as a fraction of its hard travel: the hinge's <c>targetAngle</c> or the piston's
    /// <c>targetExtension</c> (absent: the travel's low end) between <c>hardMinMaxLimits</c>. Null for a part with neither module.
    /// </summary>
    public static double? InitialFraction(PartDefinition definition)
    {
        Guard.ThrowIfNull(definition);
        foreach (var module in definition.SourceNode.Nodes)
        {
            if (!string.Equals(module.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = module.GetValues("name");
            if (names.Count == 0)
                continue;
            var name = names[0].Trim();
            string targetKey;
            if (string.Equals(name, HingeModule, StringComparison.Ordinal)) targetKey = "targetAngle";
            else if (string.Equals(name, PistonModule, StringComparison.Ordinal)) targetKey = "targetExtension";
            else continue;

            var limits = module.GetValues("hardMinMaxLimits");
            if (limits.Count == 0)
                return null;
            var parts = limits[0].Split(',');
            if (parts.Length != 2
                || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var min)
                || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var max)
                || max - min <= 1e-9)
                return null;
            var target = min;
            var values = module.GetValues(targetKey);
            if (values.Count > 0
                && !double.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out target))
                target = min;
            return System.Math.Clamp((target - min) / (max - min), 0.0, 1.0);
        }
        return null;
    }

    /// <summary>
    /// The cube at <paramref name="fraction"/> of travel: <c>0</c> to <c>50</c> over the lower half, <c>50</c> to <c>100</c>
    /// over the upper (<c>[H]</c> path between the stored positions). Null when the part lacks any of the three labels.
    /// </summary>
    public static DragCube? ForFraction(PartDragCubes cubes, double fraction)
    {
        Guard.ThrowIfNull(cubes);
        var map = cubes.ByLabel;
        if (!map.TryGetValue(Low, out var low) || !map.TryGetValue(Mid, out var mid) || !map.TryGetValue(High, out var high))
            return null;
        var f = System.Math.Clamp(fraction, 0.0, 1.0);
        return f <= 0.5 ? DragCubeBlend.Blend(low, mid, f * 2.0) : DragCubeBlend.Blend(mid, high, (f - 0.5) * 2.0);
    }
}
