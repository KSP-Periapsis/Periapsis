// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// The cradle of a capsule with an integrated decoupler (plan 890): a <c>ModuleAnchoredDecoupler</c> that names a model object as its <c>anchorName</c> and says
/// <c>partDecoupled = false</c>, so the part itself stays and only that object leaves with the stage. The three KV capsules name <c>Jettison</c>; the radial decouplers also have an
/// <c>anchorName</c> (the point their push acts from) but no <c>partDecoupled</c> line, so they are not cradles.
/// </summary>
public static class PartCradle
{
    /// <summary>
    /// The share of the part's own mass the released cradle carries (plan 1070, <c>[H]</c>). No config of the three capsules states a mass for the object (<c>ModuleAnchoredDecoupler</c>
    /// has <c>ejectionForce</c>, <c>anchorName</c>, <c>explosiveNodeID</c> and <c>partDecoupled</c>, nothing else about it), so a tenth is a design choice, to be replaced by a reading.
    /// </summary>
    public const double MassFraction = 0.1;

    /// <summary>The mass, tonnes, that leaves with the part's cradle (<see cref="MassFraction"/> of the config mass); 0 for a part without a cradle.</summary>
    public static double MassTonnes(PartDefinition definition) =>
        ObjectName(definition) is null ? 0.0 : (definition.MassTonnes ?? 0.0) * MassFraction;

    /// <summary>The model object that is released when the part's decoupler fires, or null for a part without a cradle.</summary>
    public static string? ObjectName(PartDefinition definition)
    {
        Guard.ThrowIfNull(definition);
        foreach (var module in definition.SourceNode.Nodes)
        {
            if (!string.Equals(module.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = module.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0].Trim(), "ModuleAnchoredDecoupler", StringComparison.Ordinal))
                continue;
            var decoupled = module.GetValues("partDecoupled");
            var anchor = module.GetValues("anchorName");
            if (decoupled.Count > 0 && string.Equals(decoupled[0].Trim(), "false", StringComparison.OrdinalIgnoreCase)
                && anchor.Count > 0 && anchor[0].Trim().Length > 0)
                return anchor[0].Trim();
        }
        return null;
    }
}
