// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Runtime.CompilerServices;
using Periapsis.Data.Config;

namespace Periapsis.Sim.Robotics;

/// <summary>One field of a module bound to a control axis: the field's saved name, the axis group and whether the axis is inverted for it.</summary>
public readonly record struct AxisBinding(string Field, string Axis, bool Inverted);

/// <summary>
/// plan 467: the generic part-field axis bindings a craft saves, in a module's <c>AXISGROUPS</c> node (one child node per bindable field, <c>axisGroup</c> naming the control axis, <c>None</c> when unbound, and <c>axisInverted</c> listing
/// the axes taken the other way round). Census over the install's 220 crafts (<c>[C]</c>): 109 hold an <c>AXISGROUPS</c> with 2122 <c>axisGroup</c> lines, 2101 of them <c>None</c>; the other 21, in 6 crafts, are
/// <c>sequencePosition</c> on a KAL (8: <c>MainThrottle</c> 5, <c>Yaw</c> 2, <c>TranslateZ</c> 1), <c>deployAngle</c> on rotor blades (8, all <c>TranslateZ</c>, the seahawk), <c>rpmLimit</c> and <c>servoMotorLimit</c> on rotors
/// (2 each, <c>MainThrottle</c>, the Arrow-E) and one hinge <c>targetAngle</c> on <c>TranslateZ</c>, inverted (the Val-Thopter, whose soft limits are -75 to -15 with the saved target -45, the middle of them: an axis at rest
/// holds the saved value). What an axis value means for a field is <c>[H]</c> (<see cref="Fraction"/>): the saved form carries no scale.
/// </summary>
public static class AxisBindings
{
    private const string AxisGroupsNode = "AXISGROUPS";
    private const string AxisGroupKey = "axisGroup";
    private const string AxisInvertedKey = "axisInverted";

    private static readonly IReadOnlyList<AxisBinding> None = Array.Empty<AxisBinding>();
    private static readonly ConditionalWeakTable<string, IReadOnlyList<AxisBinding>> Cache = new();

    /// <summary>The bound fields in config text that holds an <c>AXISGROUPS</c> node (a module's kept extras), cached per text instance; empty when nothing is bound.</summary>
    public static IReadOnlyList<AxisBinding> Parse(string? text)
    {
        if (string.IsNullOrEmpty(text) || !text!.Contains(AxisGroupsNode, StringComparison.Ordinal))
            return None;
        if (Cache.TryGetValue(text, out var cached))
            return cached;
        var list = None;
        var parsed = ConfigParser.Parse(text);
        if (parsed.File is { } file)
        {
            foreach (var node in file.Elements.OfType<ConfigNode>())
            {
                if (string.Equals(node.Name, AxisGroupsNode, StringComparison.Ordinal))
                    list = FromNode(node);
            }
        }
        Cache.Add(text, list);
        return list;
    }

    /// <summary>The bound fields of a module node of a craft's part.</summary>
    public static IReadOnlyList<AxisBinding> Read(ConfigNode module)
    {
        foreach (var node in module.Nodes)
        {
            if (string.Equals(node.Name, AxisGroupsNode, StringComparison.Ordinal))
                return FromNode(node);
        }
        return None;
    }

    /// <summary>The module's <c>AXISGROUPS</c> node as config text (what <see cref="Parse"/> reads), or null when the module has none.</summary>
    public static string? AxisGroupsText(ConfigNode module)
    {
        foreach (var node in module.Nodes)
        {
            if (string.Equals(node.Name, AxisGroupsNode, StringComparison.Ordinal))
                return ConfigWriter.WriteToString(new ConfigFile(new ConfigElement[] { node })).Replace("\r\n", "\n");
        }
        return null;
    }

    private static IReadOnlyList<AxisBinding> FromNode(ConfigNode axisGroups)
    {
        List<AxisBinding>? list = null;
        foreach (var field in axisGroups.Nodes)
        {
            if (field.GetValues(AxisGroupKey) is not { Count: > 0 } values)
                continue;
            var axis = values[0].Trim();
            if (axis.Length == 0 || string.Equals(axis, "None", StringComparison.OrdinalIgnoreCase))
                continue;
            var inverted = false;
            if (field.GetValues(AxisInvertedKey) is { Count: > 0 } flipped)
            {
                foreach (var name in flipped[0].Split(','))
                {
                    if (string.Equals(name.Trim(), axis, StringComparison.Ordinal))
                        inverted = true;
                }
            }
            (list ??= new List<AxisBinding>()).Add(new AxisBinding(field.Name, axis, inverted));
        }
        return list ?? None;
    }

    /// <summary>
    /// Where an axis stands as a share of the bound field's range, 0 to 1 (<c>[H]</c>): the throttle is that share itself, a signed axis (-1 to 1) puts its middle at half; an inverted binding takes the share the other way round.
    /// </summary>
    public static double Fraction(string axisName, double axisValue, bool inverted)
    {
        var f = axisName == "MainThrottle" ? System.Math.Clamp(axisValue, 0.0, 1.0) : (System.Math.Clamp(axisValue, -1.0, 1.0) + 1.0) * 0.5;
        return inverted ? 1.0 - f : f;
    }
}
