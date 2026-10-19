// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Sim.Curves;

namespace Periapsis.Data.Parts;

/// <summary>
/// The cabin and docking-port lights of a part (plan 373): a <c>ModuleColorChanger</c> that drives the shader's <c>_EmissiveColor</c> and sits in the
/// <c>Light</c> action group. Stock cockpits, pods, crew cabins and docking ports carry one (the rest of the stock install's colour changers drive
/// <c>_BurnColor</c> on the heat shields). It follows the same light switch as a <c>ModuleLight</c> (the U key), draws no EC (it has no <c>resourceAmount</c>
/// key), and moves the emissive colour along three curves of a position 0..1 at <see cref="AnimRate"/> per second.
/// </summary>
public sealed class ColorChangerSpec
{
    /// <summary>The module name.</summary>
    public const string ModuleName = "ModuleColorChanger";

    /// <summary>The shader property the stock light colour changers drive.</summary>
    public const string EmissiveProperty = "_EmissiveColor";

    /// <summary>The action group the light switch uses.</summary>
    public const string LightGroup = "Light";

    private readonly HermiteCurve? _red;
    private readonly HermiteCurve? _green;
    private readonly HermiteCurve? _blue;

    private ColorChangerSpec(double animRate, bool useRate, HermiteCurve? red, HermiteCurve? green, HermiteCurve? blue)
    {
        AnimRate = animRate;
        UseRate = useRate;
        _red = red;
        _green = green;
        _blue = blue;
    }

    /// <summary>The <c>animRate</c>: positions per second (stock 0.8, a full change in 1.25 s). Used only when <see cref="UseRate"/> is set; otherwise the colour jumps.</summary>
    public double AnimRate { get; }

    /// <summary>The <c>useRate</c> flag: true moves the position at <see cref="AnimRate"/>, false jumps to the end.</summary>
    public bool UseRate { get; }

    /// <summary>How fast the position moves, per second; infinity when the colour jumps.</summary>
    public double PositionSpeed => UseRate && AnimRate > 0.0 ? AnimRate : double.PositiveInfinity;

    /// <summary>The emissive colour (each component 0 or more, not clamped above 1) at a position 0..1 (the curves' own time axis).</summary>
    public (float R, float G, float B) ColourAt(double position)
    {
        var t = Math.Clamp(position, 0.0, 1.0);
        return (Component(_red, t), Component(_green, t), Component(_blue, t));
    }

    private static float Component(HermiteCurve? curve, double t) => curve is null ? 0f : (float)Math.Max(0.0, curve.Evaluate(t));

    /// <summary>The part's light colour changer, or null when it has none (a heat shield's burn colour changer is not one).</summary>
    public static ColorChangerSpec? TryRead(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, EcConsumerData.ModuleNodeName, StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0].Trim(), ModuleName, StringComparison.Ordinal))
                continue;
            if (!string.Equals(First(node, "shaderProperty"), EmissiveProperty, StringComparison.Ordinal)
                || !string.Equals(First(node, "defaultActionGroup"), LightGroup, StringComparison.OrdinalIgnoreCase))
                continue;
            var rate = double.TryParse(First(node, "animRate"), NumberStyles.Float, CultureInfo.InvariantCulture, out var r) ? r : 1.0;
            var useRate = !string.Equals(First(node, "useRate"), "false", StringComparison.OrdinalIgnoreCase);
            return new ColorChangerSpec(rate, useRate, Curve(node, "redCurve"), Curve(node, "greenCurve"), Curve(node, "blueCurve"));
        }
        return null;
    }

    private static HermiteCurve? Curve(ConfigNode node, string name)
    {
        foreach (var child in node.Nodes)
        {
            if (!string.Equals(child.Name, name, StringComparison.Ordinal))
                continue;
            var keys = CurveNode.Parse(child);
            return keys.Count == 0 ? null : new HermiteCurve(keys);
        }
        return null;
    }

    private static string? First(ConfigNode node, string key)
    {
        var values = node.GetValues(key);
        return values.Count > 0 && values[0].Trim().Length > 0 ? values[0].Trim() : null;
    }
}
