// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// Heat-shield ablation data read from a part's <c>MODULE { name = ModuleAblator }</c> node (plan 118 §1).
/// Corpus census of the reference install: 8 of 8 blocks (five shields and three command pods) carry the same
/// keys and values. The key names and values are the evidence; what each one means is a designed reading,
/// <b>[H]</b> throughout (see <c>PartThermalModel</c>). A key that is absent or unparseable takes the census value.
/// </summary>
public static class AblatorData
{
    public const string ModuleNodeName = "MODULE";
    public const string ModuleName = "ModuleAblator";
    public const string KeyResource = "ablativeResource";
    public const string KeyLossExp = "lossExp";
    public const string KeyLossConst = "lossConst";
    public const string KeyPyrolysisLossFactor = "pyrolysisLossFactor";
    public const string KeyReentryConductivity = "reentryConductivity";
    public const string KeyAblationTempThresh = "ablationTempThresh";

    /// <summary>Census values, used when a key is absent.</summary>
    public const string DefaultResource = "Ablator";
    public const double DefaultLossExp = -7500;
    public const double DefaultLossConst = 0.1;
    public const double DefaultPyrolysisLossFactor = 6000;
    public const double DefaultReentryConductivity = 0.01;
    public const double DefaultAblationTempThresh = 500;

    /// <summary>Build-by-part-name join. Parts without a <c>ModuleAblator</c> module are absent.</summary>
    public static IReadOnlyDictionary<string, AblatorEntry> BuildByPartName(IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);

        var dict = new Dictionary<string, AblatorEntry>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            if (TryParse(part, out var entry))
                dict[part.JoinKey] = entry;
        }
        return dict;
    }

    /// <summary>One part's ablator module, or false when it has none.</summary>
    public static bool TryParse(PartDefinition part, out AblatorEntry entry)
    {
        Guard.ThrowIfNull(part);
        entry = default;

        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, ModuleNodeName, StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0].Trim(), ModuleName, StringComparison.Ordinal))
                continue;

            var resource = node.GetValues(KeyResource) is { Count: > 0 } r && r[0].Trim().Length > 0
                ? r[0].Trim()
                : DefaultResource;
            entry = new AblatorEntry(
                part.JoinKey,
                resource,
                Read(node, KeyLossExp, DefaultLossExp),
                Read(node, KeyLossConst, DefaultLossConst),
                Read(node, KeyPyrolysisLossFactor, DefaultPyrolysisLossFactor),
                Read(node, KeyReentryConductivity, DefaultReentryConductivity),
                Read(node, KeyAblationTempThresh, DefaultAblationTempThresh));
            return true;
        }
        return false;
    }

    private static double Read(ConfigNode node, string key, double fallback)
    {
        var values = node.GetValues(key);
        return values.Count > 0
            && double.TryParse(values[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            && double.IsFinite(v)
                ? v
                : fallback;
    }
}

/// <summary>One part's <c>ModuleAblator</c> keys (plan 118 §1).</summary>
/// <param name="PartName">Part join key.</param>
/// <param name="ResourceName"><c>ablativeResource</c>: the resource the part spends.</param>
/// <param name="LossExp"><c>lossExp</c>: Arrhenius exponent, K (negative).</param>
/// <param name="LossConst"><c>lossConst</c>: rate prefactor, 1/s.</param>
/// <param name="PyrolysisLossFactor"><c>pyrolysisLossFactor</c>: heat per unit of ablator lost, kJ/kg [H].</param>
/// <param name="ReentryConductivity"><c>reentryConductivity</c>: factor on conduction while ablating [H].</param>
/// <param name="AblationTempThresh"><c>ablationTempThresh</c>: nothing is lost at or below this, K.</param>
public readonly record struct AblatorEntry(
    string PartName,
    string ResourceName,
    double LossExp,
    double LossConst,
    double PyrolysisLossFactor,
    double ReentryConductivity,
    double AblationTempThresh);
