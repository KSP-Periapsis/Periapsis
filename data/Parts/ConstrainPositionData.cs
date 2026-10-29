// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// One <c>CONSTRAINFX</c> pair of an <c>FXModuleConstrainPosition</c> block (plan 732): the node named <see cref="MoverName"/> takes the world position
/// and/or rotation of the node named <see cref="TargetName"/> every frame, as the block's two switches say.
/// </summary>
public sealed record ConstrainSpec(string TargetName, string MoverName, bool MatchPosition, bool MatchRotation);

/// <summary>Parses the position/rotation constraints of a part (plan 732). Commented-out blocks are not active (the config parser drops them).</summary>
public static class ConstrainPositionData
{
    /// <summary>Every active constraint of the part, in file order; false when it has none.</summary>
    public static bool TryParse(PartDefinition definition, out IReadOnlyList<ConstrainSpec> specs)
    {
        Guard.ThrowIfNull(definition);
        var list = new List<ConstrainSpec>();
        foreach (var module in definition.SourceNode.Nodes)
        {
            if (!string.Equals(module.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = module.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0].Trim(), "FXModuleConstrainPosition", StringComparison.Ordinal))
                continue;
            // Both switches default to off in the original (an unset block constrains nothing).
            var position = IsTrue(module, "matchPosition");
            var rotation = IsTrue(module, "matchRotation");
            if (!position && !rotation)
                continue;
            foreach (var pair in module.Nodes)
            {
                if (!string.Equals(pair.Name, "CONSTRAINFX", StringComparison.Ordinal))
                    continue;
                var target = pair.GetValues("targetName");
                var mover = pair.GetValues("moversName");
                if (target.Count == 0 || mover.Count == 0 || target[0].Trim().Length == 0 || mover[0].Trim().Length == 0)
                    continue;
                list.Add(new ConstrainSpec(target[0].Trim(), mover[0].Trim(), position, rotation));
            }
        }
        specs = list;
        return list.Count > 0;
    }

    private static bool IsTrue(ConfigNode node, string key)
    {
        var v = node.GetValues(key);
        return v.Count > 0 && string.Equals(v[0].Trim(), "true", StringComparison.OrdinalIgnoreCase);
    }
}
