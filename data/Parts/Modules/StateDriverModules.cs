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
        new RcsEmissiveDefinition(), new LookAtConstraintDefinition(),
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
            Renderers(module, "includedRenderer"), Renderers(module, "excludedRenderer"));

    /// <summary>
    /// Plan 1472: the renderer names a colour changer lists, under the singular key (<c>includedRenderer</c>) or the plural one (<c>includedRenderers</c>: 22 of the modded copy's files, the
    /// ReStock+ Pug among them), a comma-separated list; trimmed and joined with commas, null when the module names none. Only the singular key was read, so the Pug's throttle glow
    /// (<c>_TintColor</c> on <c>EngineCoreGlow</c> alone) coloured every surface, and its plain shroud became an additive black plane: invisible.
    /// </summary>
    internal static string? Renderers(ConfigNode module, string singularKey)
    {
        var raw = new List<string>();
        // Plan 1530: SystemHeat's colour animator names the same filter `includedTransformList` / `excludedTransformList` (the Near Future nuclear fuel containers'
        // `WasteLights,WasteLightsGlow`); with it unread, the colour filtered nothing and made the whole container, its hull too, an additive black surface: drawn black.
        foreach (var key in new[] { singularKey, singularKey + "s", singularKey.Replace("Renderer", "TransformList", StringComparison.Ordinal) })
            if (Text(module, key) is { } text)
                raw.AddRange(text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return raw.Count == 0 ? null : string.Join(",", raw);
    }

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
    /// <see cref="GlowDriverKind.Scalar"/>. The mod's own <c>animRate</c> smoothing (plan 1447) moves the colour linearly toward the scalar in <c>PartGlow</c>.
    /// </summary>
    private sealed class HeatColorAnimatorDefinition : ModuleBehaviourDefinition
    {
        public override string Name => "ModuleSystemHeatColorAnimator";

        public override IReadOnlyList<GlowDriverSpec> GlowDrivers(ConfigNode module, ConfigNode part) =>
            new[] { new GlowDriverSpec(GlowDriverKind.Scalar, string.Empty, 0.0, null, true, ColourOf(module), Text(module, "moduleID") ?? string.Empty, AnimRateOf(module)) };
    }

    /// <summary>Plan 1447: the colour animator's <c>animRate</c> (position units per second; the published colour changers step linearly at it), 0 when absent or not positive.</summary>
    private static double AnimRateOf(ConfigNode module) =>
        double.TryParse(Text(module, "animRate"), NumberStyles.Float, CultureInfo.InvariantCulture, out var r) && r > 0.0 && !double.IsInfinity(r) ? r : 0.0;

    /// <summary>
    /// <c>ModuleRCSEmissive</c> (plan 1447, <b>[P]</b>: published source, <c>NearFuturePropulsion/Source/RCSEmissive.cs</c>, read as text): for each thruster transform of the part's RCS module the first child
    /// mesh renderer's material gets a colour from <c>redCurve</c>, <c>greenCurve</c>, <c>blueCurve</c> and <c>alphaCurve</c> evaluated at the thruster's thrust over <c>thrusterPower</c>, every physics step with no
    /// smoothing. Here the position is the part's RCS thrust fraction (<see cref="ModuleScalarIds.RcsThrust"/>, the largest duty of its nozzles: one value for the part, not one per nozzle, <b>[H]</b>) and the
    /// colour goes to the meshes under the thruster transforms (<c>thrusterTransformName</c>: an RCS block's nozzle meshes) as their emissive colour (<c>shaderColorParameter</c>, default <c>_EmissiveColor</c>). The shipped blocks give an <c>alphaCurve</c> only; the colour of an all-zero
    /// RGB with an alpha is whatever the model's shader makes of it, so the alpha is taken as the brightness (a grey) <b>[H]</b>.
    /// </summary>
    private sealed class RcsEmissiveDefinition : ModuleBehaviourDefinition
    {
        public override string Name => "ModuleRCSEmissive";

        public override IReadOnlyList<GlowDriverSpec> GlowDrivers(ConfigNode module, ConfigNode part)
        {
            var red = Curve(module, "redCurve");
            var green = Curve(module, "greenCurve");
            var blue = Curve(module, "blueCurve");
            var alpha = Curve(module, "alphaCurve");
            if (red is null && green is null && blue is null)
            {
                if (alpha is null)
                    return Array.Empty<GlowDriverSpec>();
                red = green = blue = alpha;
            }
            string? thrusters = null;
            foreach (var node in part.Nodes)
                if (string.Equals(node.Name, "MODULE", StringComparison.Ordinal) && Text(node, "name") is "ModuleRCS" or "ModuleRCSFX" && Text(node, "thrusterTransformName") is { } t)
                {
                    thrusters = t;
                    break;
                }
            var property = Text(module, "shaderColorParameter") ?? "_EmissiveColor";
            if (thrusters is null)
                return new[] { new GlowDriverSpec(GlowDriverKind.Scalar, string.Empty, 0.0, null, true, new ColourDriver(property, red, green, blue, null, null, true), ModuleScalarIds.RcsThrust) };
            // Plan 1452: one driver per nozzle, so each nozzle glows with its own thrust (the model's n-th nozzle object follows the sim's n-th nozzle); a block with fewer nozzles leaves the rest unmatched.
            var specs = new GlowDriverSpec[ModuleScalarIds.RcsNozzleCap];
            for (var n = 0; n < specs.Length; n++)
                specs[n] = new GlowDriverSpec(GlowDriverKind.Scalar, string.Empty, 0.0, null, true, new ColourDriver(property, red, green, blue, thrusters, null, true, n), ModuleScalarIds.RcsNozzle(n));
            return specs;
        }
    }

    /// <summary>
    /// <c>ModuleAdvancedLookAtConstraint</c> (plan 1447, <b>[P]</b>: published source, <c>DeployableEngines/Source/DeployableEngines/ModuleAdvancedLookAtConstraint.cs</c>, read as text): each <c>CONSTRAINLOOKFX</c>
    /// names a model transform to turn (<c>rotatorsName</c>) and one to aim at (<c>targetName</c>); every frame after the animations the rotator's rotation looks from its position to the target's, with
    /// the target's up as the up axis. The per-axis blend (<c>axisConstrained</c>, <c>axisScales</c>) is not read: no shipped part sets it.
    /// </summary>
    private sealed class LookAtConstraintDefinition : ModuleBehaviourDefinition
    {
        public override string Name => "ModuleAdvancedLookAtConstraint";

        public override IReadOnlyList<LookConstraintSpec> LookConstraints(ConfigNode module)
        {
            var list = new List<LookConstraintSpec>();
            foreach (var node in module.Nodes)
                if (string.Equals(node.Name, "CONSTRAINLOOKFX", StringComparison.Ordinal) && Text(node, "rotatorsName") is { } rotator && Text(node, "targetName") is { } target)
                    list.Add(new LookConstraintSpec(rotator, target));
            return list;
        }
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
