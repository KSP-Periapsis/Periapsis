// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Sim.Curves;

namespace Periapsis.Data.Parts.Modules;

/// <summary>
/// Plan 1532: reads the colour a colour-changer style module node sets (its shader property, curves and renderer filters) into a <see cref="ColourDriver"/>, shared by the state-driver modules of the mod projects
/// (a throttle-following colour, a heat-following colour). Moved out of the state-driver table of plan 1403 when that moved into its mod's project.
/// </summary>
public static class ColourDriverReading
{
    /// <summary>The curve of the child node <paramref name="name"/> of <paramref name="module"/>, or null when it has none or no keys.</summary>
    public static HermiteCurve? Curve(ConfigNode module, string name)
    {
        foreach (var child in module.Nodes)
        {
            if (!string.Equals(child.Name, name, StringComparison.Ordinal))
                continue;
            var keys = CurveNode.Parse(child);
            return keys.Count == 0 ? null : new HermiteCurve(keys);
        }
        return null;
    }

    /// <summary>The colour a colour-changer module node sets (its shader property, curves and renderer filters).</summary>
    public static ColourDriver ColourOf(ConfigNode module) =>
        new(ModuleBehaviourRegistry.Text(module, "shaderProperty") ?? "_EmissiveColor", Curve(module, "redCurve"), Curve(module, "greenCurve"), Curve(module, "blueCurve"),
            Renderers(module, "includedRenderer"), Renderers(module, "excludedRenderer"));

    /// <summary>
    /// Plan 1472: the renderer names a colour changer lists, under the singular key (<c>includedRenderer</c>) or the plural one (<c>includedRenderers</c>: 22 of the modded copy's files, the
    /// ReStock+ Pug among them), a comma-separated list; trimmed and joined with commas, null when the module names none. Only the singular key was read, so the Pug's throttle glow
    /// (<c>_TintColor</c> on <c>EngineCoreGlow</c> alone) coloured every surface, and its plain shroud became an additive black plane: invisible.
    /// </summary>
    public static string? Renderers(ConfigNode module, string singularKey)
    {
        var raw = new List<string>();
        // Plan 1530: a colour animator may name the same filter `includedTransformList` / `excludedTransformList` (the Near Future nuclear fuel containers'
        // `WasteLights,WasteLightsGlow`); with it unread, the colour filtered nothing and made the whole container, its hull too, an additive black surface: drawn black.
        foreach (var key in new[] { singularKey, singularKey + "s", singularKey.Replace("Renderer", "TransformList", StringComparison.Ordinal) })
            if (ModuleBehaviourRegistry.Text(module, key) is { } text)
                raw.AddRange(text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return raw.Count == 0 ? null : string.Join(",", raw);
    }
}
