// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Mods;
using Periapsis.Data.Parts.Modules;

namespace Periapsis.Mod.NearFuture;

/// <summary>Plan 1532 (ADR-019): the registration of the state-driver modules of Near Future and Deployable Engines (plan 1403 built them; they were in the data layer's module table).</summary>
public sealed class NearFutureMod : IPeriapsisMod
{
    /// <inheritdoc />
    public string Name => "Near Future and Deployable Engines";

    /// <inheritdoc />
    public IReadOnlyList<ModuleBehaviourDefinition> Modules => StateDriverModules.All;

    /// <inheritdoc />
    public IReadOnlyDictionary<string, ModNote> CompatibilityNotes { get; } = new Dictionary<string, ModNote>(StringComparer.OrdinalIgnoreCase)
    {
        ["DeployableEngines"] = new(ModStatus.Works, "Engine hold on the deploy animation and the engine-mode clip work; look-at constraints of the Near Future mount links work.", "1403, 1447"),
    };

    /// <inheritdoc />
    public IReadOnlyDictionary<string, ModuleDocNote> ModuleNotes { get; } = new Dictionary<string, ModuleDocNote>(StringComparer.Ordinal)
    {
        ["FXModuleThrottleEffects"] = new("Deployable Engines and Near Future", "State driver: a colour changer follows throttle or engine state", "fxModuleNames, dependOnThrottle, dependOnEngineState, responseSpeed, engineName; the named colour module's moduleID, shaderProperty, redCurve, greenCurve, blueCurve, includedRenderer, excludedRenderer"),
        ["ModuleRCSEmissive"] = new("Near Future Propulsion", "State driver: the meshes under an RCS block's thruster transforms glow with the block's thrust", "redCurve, greenCurve, blueCurve, alphaCurve, shaderColorParameter; thrusterTransformName of the block's RCS module"),
        ["ModuleAdvancedLookAtConstraint"] = new("Deployable Engines and Near Future", "Model constraint: a transform is aimed at another every frame (the Near Future engines' mount links)", "CONSTRAINLOOKFX { rotatorsName, targetName }"),
        ["ModuleDeployableEngine"] = new("Deployable Engines", "State driver and engine hold: the engines wait for the deploy animation", "EngineAnimationName, WaitForAnimation"),
        ["ModuleMultiStateEngine"] = new("Deployable Engines", "State driver: the engine-mode animation", "EngineAnimationName, EngineIDAtTimeZero"),
    };
}
