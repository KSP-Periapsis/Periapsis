// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;

namespace Periapsis.Data.Science;

/// <summary>
/// The part-side config of one <c>ModuleScienceExperiment</c> (plan 404, <c>docs/33</c> section 4). Keys the module does not carry
/// read as their absent value (false, 0 or null).
/// </summary>
/// <param name="ModuleIndex">Position among the part's <c>ModuleScienceExperiment</c> modules.</param>
/// <param name="ExperimentId"><c>experimentID</c>: the experiment this module runs (empty when the module names none).</param>
/// <param name="TransmitScalar"><c>xmitDataScalar</c>: the share of the science kept when the data is transmitted (null when absent).</param>
/// <param name="DataIsCollectable"><c>dataIsCollectable</c>: a crew member can take the data from outside.</param>
/// <param name="UsageReqMaskInternal"><c>usageReqMaskInternal</c>: who may use it from inside (a crew-requirement mask, kept raw).</param>
/// <param name="UsageReqMaskExternal"><c>usageReqMaskExternal</c>: who may use it from outside (kept raw).</param>
/// <param name="CollectActionName"><c>collectActionName</c> (a localization key).</param>
/// <param name="Resettable"><c>resettable</c> (true when absent, <c>[H]</c>: 5 of 36 modules state it).</param>
/// <param name="ResettableOnEva"><c>resettableOnEVA</c> (true when absent, <c>[H]</c>).</param>
/// <param name="Rerunnable"><c>rerunnable</c>.</param>
/// <param name="ResourceToReset"><c>resourceToReset</c>: what a reset costs, or null.</param>
/// <param name="ResourceResetCost"><c>resourceResetCost</c> (0 when absent).</param>
/// <param name="SituationMask">The module's own <c>situationMask</c> (a part-level restriction), or null when absent.</param>
/// <param name="ExperimentActionName"><c>experimentActionName</c> (a localization key): the run button's text.</param>
/// <param name="ResetActionName"><c>resetActionName</c> (a localization key).</param>
/// <param name="ReviewActionName"><c>reviewActionName</c> (a localization key).</param>
/// <param name="UseStaging"><c>useStaging</c> (false on 13 of 13 experiment modules of the install).</param>
/// <param name="UseActionGroups"><c>useActionGroups</c>.</param>
/// <param name="HideUiWhenUnavailable"><c>hideUIwhenUnavailable</c>: the run button is hidden, not greyed, when it cannot run here.</param>
/// <param name="InteractionRange"><c>interactionRange</c>: how close a person outside must be, metres (null when absent).</param>
/// <param name="HasUsageMasks">True when the module states at least one usage mask.</param>
/// <param name="RequiresInventoryPart"><c>requiresInventoryPart</c> (inventory step 7): the person needs an item in their inventory (the EVA science kit, <c>[H]</c>) to run it.</param>
/// <param name="RequiresEvaSituation"><c>requiresEVASituation</c>: it can only run outside a vessel.</param>
/// <param name="Rule">Plan 1476: <c>periapsisRule</c>, written by a registered plugin module's stock equivalent (a mod project's module definition) to say how the module reads the vessel's situation (see <see cref="ScienceModuleRules"/>); null for an ordinary module.</param>
/// <param name="CustomFailMessage">Plan 1476: <c>customFailMessage</c>, the text a plugin experiment shows instead of the generic refusal when its situation does not fit (null when absent).</param>
public sealed record ScienceExperimentModule(
    int ModuleIndex,
    string ExperimentId,
    double? TransmitScalar,
    bool DataIsCollectable,
    int UsageReqMaskInternal,
    int UsageReqMaskExternal,
    string? CollectActionName,
    bool Resettable,
    bool ResettableOnEva,
    bool Rerunnable,
    string? ResourceToReset,
    double ResourceResetCost,
    int? SituationMask,
    string? ExperimentActionName = null,
    string? ResetActionName = null,
    string? ReviewActionName = null,
    bool UseStaging = false,
    bool UseActionGroups = false,
    bool HideUiWhenUnavailable = false,
    double? InteractionRange = null,
    bool HasUsageMasks = false,
    bool RequiresInventoryPart = false,
    bool RequiresEvaSituation = false,
    string? Rule = null,
    string? CustomFailMessage = null,
    double ResultScale = 1.0);

/// <summary>Reads <c>ModuleScienceExperiment</c> from part definitions and joins it to the experiment catalogue (plan 404).</summary>
public static class ScienceExperimentModules
{
    public const string ModuleName = "ModuleScienceExperiment";

    /// <summary>Part join key to its experiment modules in module order. Parts with none are absent.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<ScienceExperimentModule>> BuildByPartName(IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);
        var dict = new Dictionary<string, IReadOnlyList<ScienceExperimentModule>>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            var modules = ReadPart(part);
            if (modules.Count > 0)
                dict[part.JoinKey] = modules;
        }
        return dict;
    }

    /// <summary>The experiment modules of one part, in module order.</summary>
    public static IReadOnlyList<ScienceExperimentModule> ReadPart(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        var result = new List<ScienceExperimentModule>();
        var index = 0;
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0].Trim(), ModuleName, StringComparison.Ordinal))
                continue;
            result.Add(Read(node, index++));
        }
        return result;
    }

    /// <summary>
    /// For each experiment id, the join keys of the parts that carry a module running it, sorted. An experiment no part runs
    /// (the crew and EVA reports are taken by a person, not a part) is absent.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> CarriersByExperiment(
        IReadOnlyDictionary<string, IReadOnlyList<ScienceExperimentModule>> byPart)
    {
        Guard.ThrowIfNull(byPart);
        var map = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        foreach (var kv in byPart)
        {
            foreach (var m in kv.Value)
            {
                if (m.ExperimentId.Length == 0)
                    continue;
                if (!map.TryGetValue(m.ExperimentId, out var set))
                    map[m.ExperimentId] = set = new SortedSet<string>(StringComparer.Ordinal);
                set.Add(kv.Key);
            }
        }
        return map.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<string>)kv.Value.ToList(), StringComparer.Ordinal);
    }

    private static ScienceExperimentModule Read(ConfigNode node, int index)
    {
        string? Str(string key) => node.GetValues(key) is { Count: > 0 } v ? v[v.Count - 1].Trim() : null;
        bool Flag(string key) => Str(key) is { } t && bool.TryParse(t, out var b) && b;
        bool FlagOr(string key, bool absent) => Str(key) is { } t ? bool.TryParse(t, out var b) && b : absent;
        double? Num(string key) =>
            Str(key) is { } t && double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            && !double.IsNaN(v) && !double.IsInfinity(v) ? v : null;
        int? Int(string key) => Num(key) is { } d ? (int)d : null;
        return new ScienceExperimentModule(
            index,
            Str("experimentID") ?? "",
            Num("xmitDataScalar"),
            Flag("dataIsCollectable"),
            Int("usageReqMaskInternal") ?? 0,
            Int("usageReqMaskExternal") ?? 0,
            Str("collectActionName"),
            FlagOr("resettable", true),
            FlagOr("resettableOnEVA", true),
            Flag("rerunnable"),
            Str("resourceToReset"),
            Num("resourceResetCost") ?? 0.0,
            Int("situationMask"),
            Str("experimentActionName"),
            Str("resetActionName"),
            Str("reviewActionName"),
            Flag("useStaging"),
            Flag("useActionGroups"),
            Flag("hideUIwhenUnavailable"),
            Num("interactionRange"),
            Str("usageReqMaskInternal") is not null || Str("usageReqMaskExternal") is not null,
            Flag("requiresInventoryPart"),
            Flag("requiresEVASituation"),
            Str(ScienceModuleRules.RuleKey),
            Str("customFailMessage"),
            Num(ScienceModuleRules.ResultScaleKey) is { } scale && scale >= 0.0 ? scale : 1.0);
    }
}
