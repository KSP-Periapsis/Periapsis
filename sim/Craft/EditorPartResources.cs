// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Parts;
using Periapsis.Sim.Resources;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Plan 1868: the resources a placed part holds in the editor. A part's config lists its RESOURCE nodes, but a DLL mod may add or size a part's tanks
/// at runtime (Procedural Parts' tank has none in its config: its ModuleFuelTanks gives the liquid and oxidiser). Those are what the mod leaves the
/// part with (<see cref="ExternalModules.PartScale"/>, the kept craft nodes first); the config's are the rest. The part window, the draft's wet mass
/// and the stage readout read this list, so they all count the same tanks.
/// </summary>
public static class EditorPartResources
{
    /// <summary>
    /// The resources of <paramref name="definition"/> with its kept craft modules <paramref name="kept"/> (null for a part not yet saved): the config's
    /// names and order, each capacity and amount replaced by the module's where the module gives one, then the module's own names. The amount is the
    /// module's (or the config's), not a fill: a fill is the caller's.
    /// </summary>
    public static IReadOnlyList<PartResourceSpec> Of(PartDefinition definition, IReadOnlyList<ConfigNode>? kept)
    {
        // Plan 2076: the draft's wet mass asks for every placed part on every frame of a drag (the centre of mass, the stage readout), and the list depends
        // only on the definition and the kept craft modules: the last answer for the same two objects is kept (the kept list is the draft's own object).
        if (Memos.TryGetValue(definition, out var memo) && ReferenceEquals(memo.Kept, kept))
            return memo.Result;
        var result = Build(definition, kept);
        Memos.AddOrUpdate(definition, new CachedResources(kept, result));
        return result;
    }

    private sealed record CachedResources(IReadOnlyList<ConfigNode>? Kept, IReadOnlyList<PartResourceSpec> Result);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PartDefinition, CachedResources> Memos = new();

    private static IReadOnlyList<PartResourceSpec> Build(PartDefinition definition, IReadOnlyList<ConfigNode>? kept)
    {
        var config = CraftResourceBuilder.ParseResourceNodes(definition.SourceNode);
        if (ExternalModules.PartScale(definition, kept) is not { ResourceMaxAmounts.Count: > 0 } scale)
            return config;
        var list = new List<PartResourceSpec>(config.Count + scale.ResourceMaxAmounts.Count);
        var named = new HashSet<string>(StringComparer.Ordinal);
        foreach (var spec in config)
        {
            named.Add(spec.Name);
            if (scale.ResourceMaxAmounts.TryGetValue(spec.Name, out var max))
                list.Add(spec with { MaxAmount = max, Amount = scale.ResourceAmounts.TryGetValue(spec.Name, out var amount) ? amount : max });
            else
                list.Add(spec);
        }
        foreach (var (name, max) in scale.ResourceMaxAmounts)
        {
            if (!named.Add(name))
                continue;
            var amount = scale.ResourceAmounts.TryGetValue(name, out var moduleAmount) ? moduleAmount : max;
            list.Add(new PartResourceSpec(name, amount, max, null, ResourceFlowMode.AllVessel));
        }
        return list;
    }
}
