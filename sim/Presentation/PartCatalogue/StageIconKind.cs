// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Which icon cell a stageable part draws from the staging atlas (plan 052 §A).
/// The classifier (<see cref="StageIconClassifier"/>) maps each part to exactly one kind.
/// </summary>
public enum StageIconKind
{
    /// <summary>Fallback: launch clamps and anything not matched by a more specific rule.</summary>
    Unknown = 0,

    /// <summary>Liquid-burning engine (cell 1).</summary>
    LiquidEngine = 1,

    /// <summary>Solid booster (cell 2).</summary>
    SolidBooster = 2,

    /// <summary>Stack decoupler — splits vertically (cell 4).</summary>
    DecouplerStack = 4,

    /// <summary>Radial decoupler — splits horizontally (cell 5).</summary>
    DecouplerRadial = 5,

    /// <summary>Parachute (cell 7).</summary>
    Parachute = 7,
}

/// <summary>
/// Maps a <see cref="PartDefinition"/> to a <see cref="StageIconKind"/> (plan 052 §A).
/// <list type="number">
/// <item>An explicit <c>stagingIcon</c> key wins. Four values are recognised:
/// <c>SOLID_BOOSTER</c>, <c>LIQUID_ENGINE</c>, <c>DECOUPLER_VERT</c>, <c>DECOUPLER_HOR</c>.
/// Any other value falls through to the module rules.</item>
/// <item>Otherwise by module type:
/// an engine burning only <c>SolidFuel</c> → <see cref="StageIconKind.SolidBooster"/>;
/// any other engine → <see cref="StageIconKind.LiquidEngine"/>;
/// <c>ModuleAnchoredDecoupler</c> → <see cref="StageIconKind.DecouplerRadial"/>;
/// <c>ModuleDecouple</c> → <see cref="StageIconKind.DecouplerStack"/>;
/// <c>ModuleParachute</c> → <see cref="StageIconKind.Parachute"/>;
/// anything else stageable → <see cref="StageIconKind.Unknown"/>.</item>
/// </list>
/// </summary>
public static class StageIconClassifier
{
    private const string StagingIconKey = "stagingIcon";

    private const string SolidBoosterKey = "SOLID_BOOSTER";
    private const string LiquidEngineKey = "LIQUID_ENGINE";
    private const string DecouplerVertKey = "DECOUPLER_VERT";
    private const string DecouplerHorKey = "DECOUPLER_HOR";

    private const string SolidFuelResource = "SolidFuel";

    /// <summary>
    /// Classify <paramref name="part"/>. Returns <see cref="StageIconKind.Unknown"/> for a part
    /// that has no stage action at all — callers should filter with
    /// <see cref="PartStagingEligibility.HasStageAction"/> first when they only want stageable parts.
    /// </summary>
    public static StageIconKind Classify(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        return KindByDefinition.GetValue(part, static p => new KindBox { Kind = ClassifyUncached(p) }).Kind;
    }

    private sealed class KindBox
    {
        public StageIconKind Kind;
    }

    /// <summary>Plan 468: the kind of a definition, read once (the stage rows classified every engine and decoupler of the craft each time they were built).</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PartDefinition, KindBox> KindByDefinition = new();

    private static StageIconKind ClassifyUncached(PartDefinition part)
    {
        // 1. Explicit stagingIcon key on the PART node.
        var explicitValues = part.SourceNode.GetValues(StagingIconKey);
        if (explicitValues.Count > 0)
        {
            var key = explicitValues[0];
            if (string.Equals(key, SolidBoosterKey, StringComparison.Ordinal))
                return StageIconKind.SolidBooster;
            if (string.Equals(key, LiquidEngineKey, StringComparison.Ordinal))
                return StageIconKind.LiquidEngine;
            if (string.Equals(key, DecouplerVertKey, StringComparison.Ordinal))
                return StageIconKind.DecouplerStack;
            if (string.Equals(key, DecouplerHorKey, StringComparison.Ordinal))
                return StageIconKind.DecouplerRadial;
            // Unknown key: fall through to module rules.
        }

        // 2. Module-based classification.
        if (PartStagingEligibility.IsEngine(part))
        {
            return ClassifyEngine(part);
        }

        if (PartStagingEligibility.IsParachute(part))
            return StageIconKind.Parachute;

        if (HasModule(part, "ModuleAnchoredDecoupler"))
            return StageIconKind.DecouplerRadial;

        if (HasModule(part, "ModuleDecouple"))
            return StageIconKind.DecouplerStack;

        return StageIconKind.Unknown;
    }

    /// <summary>
    /// An engine is a solid booster when every one of its PROPELLANT entries is SolidFuel
    /// (or it has no PROPELLANT entries at all but uses SolidFuel as its demo.engine resource).
    /// Any other propellant mix makes it a liquid engine.
    /// </summary>
    private static StageIconKind ClassifyEngine(PartDefinition part)
    {
        // Stock engine: check PROPELLANT sub-nodes inside MODULE blocks.
        if (Craft.DemoEngineModule.TryParseStockEngine(part, out var spec) && spec is not null)
        {
            if (spec.Propellants.Count > 0 && OnlySolidFuel(spec.Propellants))
                return StageIconKind.SolidBooster;
            return StageIconKind.LiquidEngine;
        }

        // Demo engine: single resource name.
        if (Craft.DemoEngineModule.TryFindOnPart(part, out var demoSpec))
        {
            if (string.Equals(demoSpec.Resource, SolidFuelResource, StringComparison.Ordinal))
                return StageIconKind.SolidBooster;
            return StageIconKind.LiquidEngine;
        }

        // Engine module present but no parseable spec — default to liquid.
        return StageIconKind.LiquidEngine;
    }

    private static bool OnlySolidFuel(IReadOnlyList<Craft.PropellantEntry> propellants)
    {
        foreach (var p in propellants)
        {
            if (!string.Equals(p.Name, SolidFuelResource, StringComparison.Ordinal))
                return false;
        }
        return true;
    }

    private static bool HasModule(PartDefinition part, string moduleName)
    {
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count > 0 && string.Equals(names[0], moduleName, StringComparison.Ordinal))
                return true;
        }
        return false;
    }
}
