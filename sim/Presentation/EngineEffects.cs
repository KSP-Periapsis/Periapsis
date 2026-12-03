// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// What an engine's own <c>EFFECTS</c> blocks say its exhaust looks like in one mode (plan 357). Which flame, if any, the nozzle shows, where it is
/// anchored (<see cref="TransformName"/>), how it follows the power (<see cref="Emission"/>) and whether it carries shock diamonds.
/// </summary>
/// <param name="Style">The flame's look; null when the effects define particles but no flame (a jet's smoke trail): the head draws no flame.</param>
/// <param name="TransformName">The model transform the flame effect names, or null (use the engine's thrust transform).</param>
/// <param name="Emission">The flame effect's <c>emission</c> keys (power, scale), ascending; empty means always on at scale 1.</param>
/// <param name="Diamonds">A shock effect (<c>afterburner_shock</c>) runs with the flame.</param>
public sealed record EngineFlame(PlumeStyle? Style, string? TransformName, IReadOnlyList<(double Power, double Scale)> Emission, bool Diamonds)
{
    /// <summary>The flame's brightness scale at a power (the throttle), piecewise linear through the keys, flat outside them; 1 with no keys.</summary>
    public double EmissionAt(double power)
    {
        if (Emission.Count == 0)
            return 1.0;
        if (power <= Emission[0].Power)
            return Emission[0].Scale;
        for (var i = 1; i < Emission.Count; i++)
        {
            if (power <= Emission[i].Power)
            {
                var (p0, s0) = Emission[i - 1];
                var (p1, s1) = Emission[i];
                return p1 - p0 < 1e-9 ? s1 : s0 + (s1 - s0) * (power - p0) / (p1 - p0);
            }
        }
        return Emission[Emission.Count - 1].Scale;
    }
}

/// <summary>
/// Reads an engine part's <c>EFFECTS</c> to choose its exhaust (plan 357, the shared rule of the Godot head). Per engine mode (the <c>engineID</c> of a
/// <c>ModuleEnginesFX</c>; a <c>MultiModeEngine</c> names the two) the module's <c>powerEffectName</c>, <c>runningEffectName</c> and <c>spoolEffectName</c> name
/// effects, and each effect lists particle entries (<c>MODEL_MULTI_PARTICLE</c> by <c>modelName</c>, <c>PREFAB_PARTICLE</c> by <c>prefabName</c>). A jet's
/// entries are smoke trails only, so it shows no flame; the afterburning jets name <c>afterburner_flame</c> / <c>afterburner_shock</c>; the dual-mode engine names
/// a blue shock exhaust for closed-cycle and a red one for air-breathing. A part whose effects hold no particle entry at all (the rockets, whose exhaust is
/// declared in the part's legacy <c>fx_</c> lines) keeps the propellant-based style.
/// </summary>
public static class EngineEffects
{
    /// <summary>Plume length per style relative to a rocket's (the shock exhausts and afterburner flames are short next to a bell plume).</summary>
    public static double LengthScale(PlumeStyle style) => style switch
    {
        PlumeStyle.AfterburnerFlame => 0.5,
        PlumeStyle.ShockBlue => 0.4,
        PlumeStyle.ShockRed => 0.4,
        _ => 1.0,
    };

    /// <summary>Flame width relative to the nozzle (the shock exhausts and the afterburner flame are narrower than the bell).</summary>
    public static double WidthScale(PlumeStyle style) => style switch
    {
        PlumeStyle.AfterburnerFlame => 0.8,
        PlumeStyle.ShockBlue => 0.8,
        PlumeStyle.ShockRed => 0.8,
        _ => 1.0,
    };

    /// <summary>The flame the engine shows in a mode: <paramref name="secondary"/> selects a dual-mode engine's second mode.</summary>
    public static EngineFlame Resolve(PartDefinition? definition, bool secondary)
    {
        var fallback = new EngineFlame(ExhaustRules.StyleOf(definition), null, Array.Empty<(double, double)>(), false);
        if (definition?.SourceNode is null)
            return fallback;
        var module = ModeModule(definition.SourceNode, secondary);
        ConfigNode? effects = null;
        foreach (var child in definition.SourceNode.Nodes)
        {
            if (child.Name == "EFFECTS")
            {
                effects = child;
                break;
            }
        }
        if (module is null || effects is null)
            return fallback;

        var names = new List<string>();
        foreach (var key in new[] { "powerEffectName", "runningEffectName", "spoolEffectName" })
        {
            var values = module.GetValues(key);
            if (values.Count > 0 && !string.IsNullOrWhiteSpace(values[0]))
                names.Add(values[0].Trim());
        }

        var anyParticle = false;
        PlumeStyle? flame = null;
        string? transform = null;
        var emission = new List<(double, double)>();
        var diamonds = false;
        string? shockTransform = null;
        List<(double, double)>? shockEmission = null;
        foreach (var name in names)
        {
            foreach (var effect in effects.Nodes)
            {
                if (effect.Name != name)
                    continue;
                foreach (var entry in effect.Nodes)
                {
                    if (!IsParticleEntry(entry.Name))
                        continue;
                    var oneShot = entry.GetValues("oneShot");
                    if (oneShot.Count > 0 && oneShot[0].Trim().Equals("true", StringComparison.OrdinalIgnoreCase))
                        continue;
                    anyParticle = true;
                    var model = First(entry, "modelName") ?? First(entry, "prefabName");
                    if (model is null)
                        continue;
                    var shortName = model.Substring(model.LastIndexOf('/') + 1);
                    if (shortName == "afterburner_shock")
                    {
                        diamonds = true;
                        shockTransform = First(entry, "transformName");
                        shockEmission = Keys(entry);
                        continue;
                    }
                    var style = StyleOfEntry(shortName);
                    if (style is { } s && flame is null)
                    {
                        flame = s;
                        transform = First(entry, "transformName");
                        emission = Keys(entry);
                    }
                }
            }
        }

        if (!anyParticle)
            return fallback;
        if (flame is null && diamonds)
        {
            // The shock effect alone (the afterburning turbofan's wet mode): its diamonds are the afterburner.
            return new EngineFlame(PlumeStyle.AfterburnerFlame, shockTransform, shockEmission ?? new List<(double, double)>(), true);
        }
        return new EngineFlame(flame, transform, emission, diamonds && flame is not null);
    }

    /// <summary>
    /// Plan 2112: true for an effect node that declares particles: the original's three kinds and SmokeScreen's (a mod's <c>MODEL_MULTI_SHURIKEN_PERSIST</c> and the like, drawn by the
    /// mod's own code). An engine whose effects hold only such entries has declared its exhaust: it gets no propellant-based plume of ours (B9's F119 showed a round orange cone and disc
    /// at its square nozzle while its own flame and smoke were drawn beside it).
    /// </summary>
    public static bool IsParticleEntry(string nodeName) =>
        nodeName is "MODEL_MULTI_PARTICLE" or "MODEL_PARTICLE" or "PREFAB_PARTICLE"
        || nodeName.Contains("SHURIKEN", StringComparison.Ordinal) || nodeName.EndsWith("_PERSIST", StringComparison.Ordinal);

    /// <summary>The look a particle entry's model or prefab name stands for; null when it is no flame (smoke, light, sparks).</summary>
    public static PlumeStyle? StyleOfEntry(string name) => name switch
    {
        "afterburner_flame" => PlumeStyle.AfterburnerFlame,
        "shockExhaust_blue" or "shockExhaust_blue_small" or "exhaustFlames_blue" or "diamondBlue" => PlumeStyle.ShockBlue,
        "shockExhaust_red_small" => PlumeStyle.ShockRed,
        "IonPlume" => PlumeStyle.Ion,
        "Monoprop_small" or "Monoprop_medium" or "Monoprop_big" => PlumeStyle.Monopropellant,
        "SRB_Large" or "SRB_LargeSparks" or "LES_Thruster" => PlumeStyle.Solid,
        "ks1_Exhaust" or "ks25_Exhaust" or "ksX_Exhaust" or "hydroLOXFlame" => PlumeStyle.LiquidFuelOxidizer,
        _ when name.StartsWith("fx_exhaustFlame_blue", StringComparison.Ordinal) => PlumeStyle.LiquidFuelOnly,
        _ when name.StartsWith("fx_exhaustFlame_", StringComparison.Ordinal) => PlumeStyle.LiquidFuelOxidizer,
        _ => null,
    };

    internal static string? First(ConfigNode node, string key)
    {
        var values = node.GetValues(key);
        return values.Count > 0 && !string.IsNullOrWhiteSpace(values[0]) ? values[0].Trim() : null;
    }

    internal static List<(double, double)> Keys(ConfigNode entry, string key = "emission")
    {
        var keys = new List<(double, double)>();
        foreach (var raw in entry.GetValues(key))
        {
            var parts = raw.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2
                && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var power)
                && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var scale))
                keys.Add((power, scale));
        }
        keys.Sort((a, b) => a.Item1.CompareTo(b.Item1));
        return keys;
    }

    /// <summary>The engine module of the mode: with a <c>MultiModeEngine</c> the module whose <c>engineID</c> is the primary or secondary id, else the first engine module.</summary>
    internal static ConfigNode? ModeModule(ConfigNode part, bool secondary)
    {
        var modules = new List<ConfigNode>();
        ConfigNode? multi = null;
        foreach (var child in part.Nodes)
        {
            if (child.Name != "MODULE")
                continue;
            var n = First(child, "name");
            if (n == "ModuleEngines" || n == "ModuleEnginesFX")
                modules.Add(child);
            else if (n == "MultiModeEngine")
                multi = child;
        }
        if (modules.Count == 0)
            return null;
        if (multi is not null)
        {
            var id = First(multi, secondary ? "secondaryEngineID" : "primaryEngineID");
            foreach (var m in modules)
            {
                if (id is not null && First(m, "engineID") == id)
                    return m;
            }
            return modules[System.Math.Min(secondary ? 1 : 0, modules.Count - 1)];
        }
        return modules[0];
    }
}
