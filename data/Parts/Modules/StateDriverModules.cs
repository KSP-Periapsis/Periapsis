// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Sim.Curves;

namespace Periapsis.Data.Parts.Modules;

/// <summary>
/// Plan 1403 (F5 of plan 1387): the plugin modules that only make a part's animation or colour follow part state. Each is one <see cref="ModuleBehaviourDefinition"/> that returns
/// <see cref="GlowDriverSpec"/>s (<see cref="ModuleBehaviourDefinition.GlowDrivers"/>); the presentation layer plays them (<c>PartGlow</c>) and the heads write the result into the part's
/// materials and nodes. Provenance <b>[P]</b>: the keys are the shipped configs'; the rules are read as text from the mods' published source
/// (<c>ModuleDeployableEngine</c>: https://github.com/post-kerbin-mining-corporation/DeployableEngines/blob/master/Source/DeployableEngines/ModuleDeployableEngine.cs). The source of
/// <c>FXModuleThrottleEffects</c> was not found in the mods' public repositories, so its rule is <b>[H]</b>: it is taken to follow the stock <c>FXModuleAnimateThrottle</c> convention
/// (the position follows the throttle while the engine runs, at <c>responseSpeed</c>), which is what its keys say.
/// </summary>
public static class StateDriverModules
{
    /// <summary>The definitions registered by <see cref="ModuleBehaviourRegistry"/>.</summary>
    public static IReadOnlyList<ModuleBehaviourDefinition> All { get; } = new ModuleBehaviourDefinition[]
    {
        new ThrottleEffectsDefinition(), new DeployableEngineDefinition(), new MultiStateEngineDefinition(), new HeatColorAnimatorDefinition(),
    };

    private const string ColorChanger = "ModuleColorChanger";

    private static string? Text(ConfigNode node, string key) => ModuleBehaviourRegistry.Text(node, key);

    private static HermiteCurve? Curve(ConfigNode module, string name)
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
    internal static ColourDriver ColourOf(ConfigNode module) =>
        new(Text(module, "shaderProperty") ?? "_EmissiveColor", Curve(module, "redCurve"), Curve(module, "greenCurve"), Curve(module, "blueCurve"),
            Text(module, "includedRenderer"), Text(module, "excludedRenderer"));

    private static bool IsTrue(string? value) => value is not null && value.Equals("true", StringComparison.OrdinalIgnoreCase);

    /// <summary><c>FXModuleThrottleEffects</c>: <c>fxModuleNames</c> names <c>ModuleColorChanger</c>s (by <c>moduleID</c>) whose position follows the engine's throttle (<c>dependOnThrottle</c>) or state.</summary>
    private sealed class ThrottleEffectsDefinition : ModuleBehaviourDefinition
    {
        public override string Name => "FXModuleThrottleEffects";

        public override IReadOnlyList<GlowDriverSpec> GlowDrivers(ConfigNode module, ConfigNode part)
        {
            var names = Text(module, "fxModuleNames");
            var onThrottle = IsTrue(Text(module, "dependOnThrottle"));
            var onState = IsTrue(Text(module, "dependOnEngineState"));
            if (names is null || (!onThrottle && !onState))
                return Array.Empty<GlowDriverSpec>();
            var speed = double.TryParse(Text(module, "responseSpeed"), NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && s > 0 ? s : PartGlowData.DefaultResponseSpeed;
            var result = new List<GlowDriverSpec>();
            foreach (var wanted in names.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                foreach (var node in part.Nodes)
                {
                    if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal) || !string.Equals(Text(node, "name"), ColorChanger, StringComparison.Ordinal)
                        || !string.Equals(Text(node, "moduleID"), wanted, StringComparison.Ordinal))
                        continue;
                    result.Add(new GlowDriverSpec(onThrottle ? GlowDriverKind.EngineThrottle : GlowDriverKind.EngineState, string.Empty, speed, Text(module, "engineName"), true, ColourOf(node)));
                }
            }
            return result;
        }
    }

    /// <summary>
    /// <c>ModuleSystemHeatColorAnimator</c> (plan 1440, <b>[P]</b>: published source, <c>ModuleSystemHeatColorAnimator.cs</c>): a colour whose position is a scalar that another module sets by this animator's
    /// <c>moduleID</c> (a radiator: its loop's temperature over the radiator's range; a resource animator: a tank's fill). The sim works the scalar out (<c>IScalarModule</c>) and the heads read it as
    /// <see cref="GlowDriverKind.Scalar"/>. The mod's own <c>animRate</c> smoothing of the colour is not applied: the scalar already moves at the radiator's <c>heatAnimationRate</c>.
    /// </summary>
    private sealed class HeatColorAnimatorDefinition : ModuleBehaviourDefinition
    {
        public override string Name => "ModuleSystemHeatColorAnimator";

        public override IReadOnlyList<GlowDriverSpec> GlowDrivers(ConfigNode module, ConfigNode part) =>
            new[] { new GlowDriverSpec(GlowDriverKind.Scalar, string.Empty, 0.0, null, true, ColourOf(module), Text(module, "moduleID") ?? string.Empty) };
    }

    private static string? ClipOf(ConfigNode module) => Text(module, "EngineAnimationName");

    /// <summary>
    /// <c>ModuleDeployableEngine</c>: the clip <c>EngineAnimationName</c> plays forward when the engine is activated and back when it is shut down; the engines stay off until the clip has reached
    /// <c>WaitForAnimation</c> (source text, [P]). The clip's length is not known to the sim, so the position is integrated at a project-chosen rate (<c>ModuleEngineDeploy</c>, [H]).
    /// A <c>WaitForAnimation</c> of 0 holds nothing: the source never plays the clip then (a gap in the mod), so the engine fires at once.
    /// </summary>
    private sealed class DeployableEngineDefinition : ModuleBehaviourDefinition
    {
        public override string Name => "ModuleDeployableEngine";

        public override IReadOnlyList<GlowDriverSpec> GlowDrivers(ConfigNode module, ConfigNode part) =>
            ClipOf(module) is { } clip ? new[] { new GlowDriverSpec(GlowDriverKind.ModuleState, clip, 0.0) } : Array.Empty<GlowDriverSpec>();

        public override double? EngineHoldPosition(ConfigNode module) =>
            double.TryParse(Text(module, "WaitForAnimation"), NumberStyles.Float, CultureInfo.InvariantCulture, out var w) && w > 0.0 ? Math.Min(w, 1.0) : null;
    }

    /// <summary><c>ModuleMultiStateEngine</c>: the clip sits at its start in the engine mode <c>EngineIDAtTimeZero</c> and at its end in the other mode.</summary>
    private sealed class MultiStateEngineDefinition : ModuleBehaviourDefinition
    {
        public override string Name => "ModuleMultiStateEngine";

        public override IReadOnlyList<GlowDriverSpec> GlowDrivers(ConfigNode module, ConfigNode part) =>
            ClipOf(module) is { } clip ? new[] { new GlowDriverSpec(GlowDriverKind.EngineMode, clip, 0.05, Text(module, "EngineIDAtTimeZero")) } : Array.Empty<GlowDriverSpec>();
    }
}
