// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// The <c>position = x, y, z</c> line of the <c>MODEL</c> block of a part that has exactly one (plan 840). The three KV capsules and the Mk2 capsule put their model 0.2 or
/// 0.25 up in the part frame and place their bottom stack node (-0.675, -0.5) for the shifted model; a head that ignored the line drew the model that far too low, so the
/// node sat inside the integrated decoupler. Parts with several <c>MODEL</c> blocks (engines with shrouds, fairings with a truss) keep their own placement and read zero here.
/// </summary>
public static class PartModelBlockPosition
{
    /// <summary>The offset in the part's frame, (0,0,0) when the part has no single MODEL block with a position line.</summary>
    public static (double X, double Y, double Z) Read(PartDefinition definition)
    {
        var node = definition.SourceNode;
        if (node.Name != PartDefinition.NodeName)
            node = FirstPart(node) ?? node;
        if (node.GetValues("model").Count > 0)
            return (0, 0, 0);
        ConfigNode? only = null;
        foreach (var child in node.Nodes)
        {
            if (child.Name != "MODEL" || child.GetValues("model").Count == 0)
                continue;
            if (only is not null)
                return (0, 0, 0);
            only = child;
        }
        if (only is null)
            return (0, 0, 0);
        var lines = only.GetValues("position");
        if (lines.Count == 0)
            return (0, 0, 0);
        var parts = lines[0].Split(',');
        if (parts.Length == 3
            && double.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
            && double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
            && double.TryParse(parts[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var z))
            return (x, y, z);
        return (0, 0, 0);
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
