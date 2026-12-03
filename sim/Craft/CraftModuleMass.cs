// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Plan 1778: the dry mass a placed part weighs when a mod module sizes it. The editor draft takes that mass from the module
/// (<c>EditorAssemblyDraftCraftLoader</c>, plan 1761) and the craft file keeps the module's state; the launch builds the craft from
/// that file, so its dry mass is the same number. A part no module sizes keeps its catalogue mass.
/// </summary>
public static class CraftModuleMass
{
    /// <summary>The definition bound to the mass its craft part's modules report (the definition itself when none reports one).</summary>
    public static PartDefinition Bind(CraftPart craftPart, PartDefinition definition, IReadOnlyDictionary<string, PartDefinition> catalogue)
    {
        if (ExternalModules.Provider is null)
            return definition;
        return ExternalModules.PartScale(definition, NodesOf(craftPart, ModuleSupport.For(catalogue))) is { MassTonnes: > 0 } scale
            ? definition.WithModuleMass(scale.MassTonnes)
            : definition;
    }

    /// <summary>
    /// Plan 2055: the factor a DLL module's rescale puts on a stock engine's maximum thrust (its <c>maxThrust</c> as the module left it over the config's). The
    /// engine's thrust and fuel flow follow it (<see cref="CraftAssemblyPart.EngineThrustFactor"/>). 1 for a part that is no engine or that no module resized.
    /// </summary>
    public static double EngineThrustFactor(CraftPart craftPart, PartDefinition? definition, IReadOnlyDictionary<string, PartDefinition> catalogue)
    {
        if (ExternalModules.Provider is null || definition is null || !DemoEngineModule.TryParseStockEngine(definition, out var spec) || spec is null
            || spec.MaxThrustKiloNewtons <= 0)
            return 1.0;
        return ExternalModules.PartScale(definition, NodesOf(craftPart, ModuleSupport.For(catalogue))) is { EngineMaxThrustKn: > 0 } scale
            ? scale.EngineMaxThrustKn!.Value / spec.MaxThrustKiloNewtons
            : 1.0;
    }

    /// <summary>
    /// The saved state a module sizes a craft part from: its kept MODULE nodes with its RESOURCE and ATTACHNODE nodes (plan 1775), or null when the part saved none
    /// (a default tank: the module gives its default size).
    /// </summary>
    public static IReadOnlyList<ConfigNode>? NodesOf(CraftPart craftPart, ModuleSupport modules)
    {
        var kept = modules.KeptNodesOf(craftPart.ChildNodes) ?? Array.Empty<ConfigNode>();
        var nodes = kept.Concat(craftPart.ChildNodes.Where(n => n.Name is "RESOURCE" or "ATTACHNODE")).ToList();
        return nodes.Count > 0 ? nodes : null;
    }
}
