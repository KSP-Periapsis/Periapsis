// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Periapsis.Data.Parts;

/// <summary>
/// Which parts provide stability assist and at what service level (plan 408): every part with a <c>ModuleSAS</c> (16 of the 516 parts of the install: probe cores and an avionics cone),
/// with the module's <c>SASServiceLevel</c> (levels 1 to 3 on 11, absent on 5, read as 0). The level says how many of the advanced assist modes the part's controller can hold; which level
/// opens which mode is an owner observation (plan 408).
/// </summary>
public static class SasServiceData
{
    /// <summary>The module's name.</summary>
    public const string ModuleName = "ModuleSAS";

    /// <summary>The key that carries the level.</summary>
    public const string KeyLevel = "SASServiceLevel";

    /// <summary>Part name (join key) to service level, for every part that has the module.</summary>
    public static IReadOnlyDictionary<string, int> BuildByPartName(IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            if (TryReadLevel(part, out var level))
                result[part.JoinKey] = level;
        }
        return result;
    }

    /// <summary>True when the part has a <c>ModuleSAS</c>; <paramref name="level"/> is its <c>SASServiceLevel</c> (0 when absent).</summary>
    public static bool TryReadLevel(PartDefinition part, out int level)
    {
        level = 0;
        var found = false;
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0].Trim(), ModuleName, StringComparison.Ordinal))
                continue;
            found = true;
            var values = node.GetValues(KeyLevel);
            if (values.Count > 0 && int.TryParse(values[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var l))
                level = Math.Max(level, l);
        }
        return found;
    }
}
