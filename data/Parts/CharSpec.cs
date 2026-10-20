// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.Data.Config;
using Periapsis.Sim.Curves;

namespace Periapsis.Data.Parts;

/// <summary>
/// The char of an ablative heat shield (plan 448): a <c>ModuleAblator</c> with <c>useChar</c> whose <c>charModuleName</c> names a <c>ModuleColorChanger</c> of the same part
/// (<c>moduleID</c>) that drives the shader's <c>_BurnColor</c> along four curves of a position 0..1. Census of the install: 5 parts (four stock shields and the
/// 1.5 m Making History shield) carry both modules; the three Making History pods name a char module they do not have. Stock curves: red, green and blue run
/// 0 to 1 over the position, alpha is 0.8 throughout. What position means is chosen: the fraction of ablator left, so a fresh shield is white (no burn) and a
/// spent one black <b>[H]</b>; the config gives the curves, not the input.
/// </summary>
public sealed class CharSpec
{
    /// <summary>The colour changer's shader property for the char.</summary>
    public const string BurnProperty = "_BurnColor";

    private readonly HermiteCurve? _red;
    private readonly HermiteCurve? _green;
    private readonly HermiteCurve? _blue;
    private readonly HermiteCurve? _alpha;

    private CharSpec(HermiteCurve? red, HermiteCurve? green, HermiteCurve? blue, HermiteCurve? alpha)
    {
        _red = red;
        _green = green;
        _blue = blue;
        _alpha = alpha;
    }

    /// <summary>The burn colour (RGB 0..1) and its alpha at a position 0..1 (the curves' own time axis); a missing curve reads 1, no change.</summary>
    public (float R, float G, float B, float A) ColourAt(double position)
    {
        var t = Math.Clamp(position, 0.0, 1.0);
        return (Component(_red, t), Component(_green, t), Component(_blue, t), Component(_alpha, t));
    }

    private static float Component(HermiteCurve? curve, double t) => curve is null ? 1f : (float)Math.Clamp(curve.Evaluate(t), 0.0, 1.0);

    /// <summary>The part's char colour changer, or null when it has none (no ablator char, or the named module is missing).</summary>
    public static CharSpec? TryRead(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        string? moduleId = null;
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!IsModule(node, AblatorData.ModuleName))
                continue;
            if (string.Equals(First(node, "useChar"), "true", StringComparison.OrdinalIgnoreCase))
                moduleId = First(node, "charModuleName");
            break;
        }
        if (moduleId is null)
            return null;
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!IsModule(node, ColorChangerSpec.ModuleName)
                || !string.Equals(First(node, "moduleID"), moduleId, StringComparison.Ordinal)
                || !string.Equals(First(node, "shaderProperty"), BurnProperty, StringComparison.Ordinal))
                continue;
            return new CharSpec(Curve(node, "redCurve"), Curve(node, "greenCurve"), Curve(node, "blueCurve"), Curve(node, "alphaCurve"));
        }
        return null;
    }

    private static bool IsModule(ConfigNode node, string name)
    {
        if (!string.Equals(node.Name, AblatorData.ModuleNodeName, StringComparison.Ordinal))
            return false;
        var names = node.GetValues("name");
        return names.Count > 0 && string.Equals(names[0].Trim(), name, StringComparison.Ordinal);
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
