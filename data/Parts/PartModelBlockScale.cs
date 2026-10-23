// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// The <c>scale = x, y, z</c> line of the <c>MODEL</c> block that names a part's model (plan 526). The three fairing bases share one mesh and differ only by this line
/// (1,1,1 / 1.5,1,1.5 / 2,2,2 / 3,3,3): a head that ignored it drew the 1.875 m base at the size of the 1.25 m one.
/// It multiplies the drawn model after the model's own root scale and <see cref="PartDefinition.ModelScale"/>. A part with a part-level <c>model</c> key has no MODEL block.
/// </summary>
public static class PartModelBlockScale
{
    /// <summary>The per-axis factor (model axes), 1,1,1 when the part's model block has no scale line.</summary>
    public static (double X, double Y, double Z) Read(PartDefinition definition)
    {
        var node = definition.SourceNode;
        if (node.Name != PartDefinition.NodeName)
            node = FirstPart(node) ?? node;
        if (node.GetValues("model").Count > 0)
            return (1, 1, 1);
        foreach (var child in node.Nodes)
        {
            if (child.Name != "MODEL" || child.GetValues("model").Count == 0)
                continue;
            var lines = child.GetValues("scale");
            if (lines.Count == 0)
                break;
            var parts = lines[0].Split(',');
            if (parts.Length == 3
                && double.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                && double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
                && double.TryParse(parts[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var z)
                && x > 0 && y > 0 && z > 0)
                return (x, y, z);
            break;
        }
        return (1, 1, 1);
    }

    private static ConfigNode? FirstPart(ConfigNode node)
    {
        if (node.Name == PartDefinition.NodeName)
            return node;
        foreach (var child in node.Nodes)
        {
            if (FirstPart(child) is { } found)
                return found;
        }
        return null;
    }
}
