// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>What drives one glow animation of a part (plan 295).</summary>
public enum GlowDriverKind
{
    /// <summary>A throttle animation (<c>FXModuleAnimateThrottle</c> with <c>dependOnThrottle</c>): the clip position follows the thrust fraction while the engine runs.</summary>
    EngineThrottle,

    /// <summary>An engine state animation (<c>FXModuleAnimateThrottle</c> without <c>dependOnThrottle</c>): the clip is at its end while the engine runs and at its start while it does not.</summary>
    EngineState,

    /// <summary>A heat animation (<c>ModuleAnimateHeat</c> <c>ThermalAnim</c>): the clip position follows the part's temperature.</summary>
    Heat,

    /// <summary>A light's own animation (<c>ModuleLight</c> <c>animationName</c>, plan 373): the clip position is the light's brightness 0..1, already faded, so it has no lag of its own.</summary>
    LightSwitch,
}

/// <summary>One animation of a part that a runtime input drives (plan 295, docs of the plan: census).</summary>
/// <param name="Kind">What drives it.</param>
/// <param name="ClipName">The model animation clip it plays.</param>
/// <param name="ResponseSpeed">The config's <c>responseSpeed</c> (0 for a heat animation, which has none).</param>
/// <param name="EngineName">The config's <c>engineName</c> (plan 501): the engine mode the module follows (a turbojet's <c>Dry</c> and <c>Wet</c> modes each have their own nozzle clip and the heat clip is the <c>Wet</c> one), or null for every mode.</param>
/// <param name="PlaysByPosition">False when the module says <c>affectTime = false</c> (the turbofan's fan spin: the config sets a speed, not a position); such a clip is not played by position (plan 501).</param>
public readonly record struct GlowDriverSpec(GlowDriverKind Kind, string ClipName, double ResponseSpeed, string? EngineName = null, bool PlaysByPosition = true);

/// <summary>
/// The glow-driving animation modules of a part, read from its config (plan 295). Stock engines declare their emissive glow as animations on the
/// model that a module plays: <c>FXModuleAnimateThrottle</c> (38 modules on 29 parts of the stock install, 36 of them with <c>dependOnThrottle</c>) and
/// <c>ModuleAnimateHeat</c> (16 modules on 16 parts). The clips animate the material's <c>_EmissiveColor</c>; which materials and what colours is the
/// model's (<c>Periapsis.Sim.Presentation.PartGlow</c> reads the clip). <c>ModuleColorChanger</c> (cabin and docking-port lights, heat-shield char) is not
/// read here: the lights have no sim state to follow.
/// </summary>
public static class PartGlowData
{
    /// <summary>The module that plays an animation from the engine's throttle or state.</summary>
    public const string AnimateThrottleModule = "FXModuleAnimateThrottle";

    /// <summary>The module that plays an animation from the part's temperature.</summary>
    public const string AnimateHeatModule = "ModuleAnimateHeat";

    /// <summary>The <c>responseSpeed</c> taken when a module states none (the stock value on 28 of 38 modules).</summary>
    public const double DefaultResponseSpeed = 0.001;

    /// <summary>The glow drivers of <paramref name="part"/>, in config order; empty when it has none.</summary>
    public static IReadOnlyList<GlowDriverSpec> Parse(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        var result = new List<GlowDriverSpec>();
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0)
                continue;
            var module = names[0].Trim();
            if (module == AnimateThrottleModule)
            {
                var clip = First(node, "animationName");
                if (clip is null)
                    continue;
                var onThrottle = IsTrue(First(node, "dependOnThrottle"));
                var onState = IsTrue(First(node, "dependOnEngineState"));
                if (!onThrottle && !onState)
                    continue;
                var speed = double.TryParse(First(node, "responseSpeed"), NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && s > 0 ? s : DefaultResponseSpeed;
                var affectTime = First(node, "affectTime");
                result.Add(new GlowDriverSpec(onThrottle ? GlowDriverKind.EngineThrottle : GlowDriverKind.EngineState, clip, speed,
                    First(node, "engineName"), affectTime is null || !affectTime.Equals("false", StringComparison.OrdinalIgnoreCase)));
            }
            else if (module == AnimateHeatModule && First(node, "ThermalAnim") is { } thermal)
            {
                result.Add(new GlowDriverSpec(GlowDriverKind.Heat, thermal, 0.0));
            }
        }
        return result;
    }

    /// <summary>The light animation of <paramref name="part"/> (plan 373): the <c>ModuleLight</c>'s <c>animationName</c> as a <see cref="GlowDriverKind.LightSwitch"/> driver, or none.</summary>
    public static IReadOnlyList<GlowDriverSpec> ParseLights(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        var result = new List<GlowDriverSpec>();
        if (ModuleLightSpec.TryRead(part) is { AnimationName: { } clip })
            result.Add(new GlowDriverSpec(GlowDriverKind.LightSwitch, clip, 0.0));
        return result;
    }

    private static string? First(ConfigNode node, string key)
    {
        var values = node.GetValues(key);
        return values.Count > 0 && values[0].Trim().Length > 0 ? values[0].Trim() : null;
    }

    private static bool IsTrue(string? value) => value is not null && value.Equals("true", StringComparison.OrdinalIgnoreCase);
}
