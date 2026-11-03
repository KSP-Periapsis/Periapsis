// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// One <c>MODEL_MULTI_PARTICLE</c> entry of a part's <c>EFFECTS</c> that names a model of its own (plan 1444): the effect model whose embedded
/// particle emitters (docs/02 section 8.8.4) the head draws at <see cref="TransformName"/>, scaled by the part's power through
/// <see cref="Emission"/> (how many particles) and <see cref="Speed"/> (how fast).
/// </summary>
/// <param name="ModelName">The <c>modelName</c> as written (path under GameData, no extension).</param>
/// <param name="TransformName">The part model transform it hangs under, or null (the part's thrust transform).</param>
/// <param name="Emission">The <c>emission</c> keys (power, scale), ascending; empty means 1.</param>
/// <param name="Speed">The <c>speed</c> keys (power, scale), ascending; empty means 1.</param>
/// <param name="LocalPosition">The entry's <c>localPosition</c> (metres, the transform's own frame).</param>
/// <param name="LocalRotationDegrees">The entry's <c>localRotation</c> (Euler degrees).</param>
/// <param name="LocalScale">The entry's <c>localScale</c>.</param>
public sealed record ModelEmitterEntry(
    string ModelName,
    string? TransformName,
    IReadOnlyList<(double Power, double Scale)> Emission,
    IReadOnlyList<(double Power, double Scale)> Speed,
    (double X, double Y, double Z) LocalPosition,
    (double X, double Y, double Z) LocalRotationDegrees,
    (double X, double Y, double Z) LocalScale);

/// <summary>
/// Reads a part's <c>EFFECTS</c> for the model-embedded particle entries the head draws itself (plan 1444, item F2 of plan 1387). An engine's effects are the
/// ones its engine module names (<c>powerEffectName</c>, <c>runningEffectName</c>, <c>spoolEffectName</c>, as <see cref="EngineEffects"/>), an RCS block's the
/// <c>runningEffectName</c> of its <c>ModuleRCS</c>. An entry counts when it names a <c>modelName</c> outside the stock <c>Squad</c> folder (the stock models are
/// prefabs the head draws by name through <see cref="EngineEffects.StyleOfEntry"/> or the RCS cone, and are left exactly as they were), and is not a one-shot.
/// </summary>
public static class ModelEmitterEffects
{
    /// <summary>The entries to draw for an engine mode; empty for a part with none (every stock part).</summary>
    public static IReadOnlyList<ModelEmitterEntry> ForEngine(PartDefinition? definition, bool secondary)
    {
        if (definition?.SourceNode is not { } part)
            return Array.Empty<ModelEmitterEntry>();
        var module = EngineEffects.ModeModule(part, secondary);
        return module is null ? Array.Empty<ModelEmitterEntry>() : Read(part, module, new[] { "powerEffectName", "runningEffectName", "spoolEffectName" });
    }

    /// <summary>The entries to draw for an RCS block; empty for a part with none.</summary>
    public static IReadOnlyList<ModelEmitterEntry> ForRcs(PartDefinition? definition)
    {
        if (definition?.SourceNode is not { } part)
            return Array.Empty<ModelEmitterEntry>();
        foreach (var child in part.Nodes)
        {
            if (child.Name != "MODULE")
                continue;
            var name = EngineEffects.First(child, "name");
            if (name is "ModuleRCS" or "ModuleRCSFX")
                return Read(part, child, new[] { "runningEffectName" });
        }
        return Array.Empty<ModelEmitterEntry>();
    }

    private static IReadOnlyList<ModelEmitterEntry> Read(ConfigNode part, ConfigNode module, string[] keys)
    {
        ConfigNode? effects = null;
        foreach (var child in part.Nodes)
        {
            if (child.Name == "EFFECTS")
            {
                effects = child;
                break;
            }
        }
        if (effects is null)
            return Array.Empty<ModelEmitterEntry>();

        var result = new List<ModelEmitterEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var key in keys)
        {
            var name = EngineEffects.First(module, key);
            if (name is null || !seen.Add(name))
                continue;
            foreach (var effect in effects.Nodes)
            {
                if (effect.Name != name)
                    continue;
                foreach (var entry in effect.Nodes)
                {
                    if (entry.Name != "MODEL_MULTI_PARTICLE" && entry.Name != "MODEL_PARTICLE")
                        continue;
                    var oneShot = EngineEffects.First(entry, "oneShot");
                    if (oneShot is not null && oneShot.Equals("true", StringComparison.OrdinalIgnoreCase))
                        continue;
                    var model = EngineEffects.First(entry, "modelName");
                    if (model is null || IsStock(model))
                        continue;
                    result.Add(new ModelEmitterEntry(
                        model,
                        EngineEffects.First(entry, "transformName"),
                        EngineEffects.Keys(entry, "emission"),
                        EngineEffects.Keys(entry, "speed"),
                        Vector(entry, "localPosition", 0.0),
                        Vector(entry, "localRotation", 0.0),
                        Vector(entry, "localScale", 1.0)));
                }
            }
        }
        return result;
    }

    /// <summary>True for the original game's own effect folder: those models are prefabs, not <c>.mu</c> files, and keep their existing look.</summary>
    internal static bool IsStock(string modelName) =>
        modelName.StartsWith("Squad/", StringComparison.OrdinalIgnoreCase) || modelName.StartsWith("Squad\\", StringComparison.OrdinalIgnoreCase);

    private static (double X, double Y, double Z) Vector(ConfigNode entry, string key, double fallback)
    {
        var raw = EngineEffects.First(entry, key);
        if (raw is null)
            return (fallback, fallback, fallback);
        var parts = raw.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 3
            && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
            && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
            && double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var z))
            return (x, y, z);
        return (fallback, fallback, fallback);
    }

    /// <summary>A power curve's value at a power (piecewise linear through the keys, flat outside them); <paramref name="whenEmpty"/> with no keys.</summary>
    public static double CurveAt(IReadOnlyList<(double Power, double Scale)> keys, double power, double whenEmpty = 1.0)
    {
        if (keys.Count == 0)
            return whenEmpty;
        if (power <= keys[0].Power)
            return keys[0].Scale;
        for (var i = 1; i < keys.Count; i++)
        {
            if (power <= keys[i].Power)
            {
                var (p0, s0) = keys[i - 1];
                var (p1, s1) = keys[i];
                return p1 - p0 < 1e-9 ? s1 : s0 + (s1 - s0) * (power - p0) / (p1 - p0);
            }
        }
        return keys[keys.Count - 1].Scale;
    }
}
