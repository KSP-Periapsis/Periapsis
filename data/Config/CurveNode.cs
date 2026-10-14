// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Sim.Curves;

namespace Periapsis.Data.Config;

/// <summary>
/// Parses a curve node's repeated <c>key = ...</c> pairs (docs/01-config-container-format.md §6) into
/// an ordered list of <see cref="Keyframe"/>. Handles both arities per key line — 2-field
/// <c>time value</c> and 4-field <c>time value inTangent outTangent</c> — since both occur within the
/// same corpus and even, in principle, within the same node (docs/01 §6: "Two arities occur, and both
/// appear within the same corpus"). Reused by <c>data/Physics/PhysicsConfig.cs</c> (Block 2) and, in a
/// later block, by the atmosphere temperature curve's text serialization.
/// </summary>
public static class CurveNode
{
    /// <summary>
    /// Parse every <c>key</c> pair on <paramref name="node"/>, in document order, into keyframes.
    /// A line with 2 space-separated fields becomes <see cref="Keyframe.Implicit"/>; a line with 4
    /// fields becomes <see cref="Keyframe.Explicit"/>. Throws on a key line with any other field count,
    /// or a non-numeric field, naming the offending value.
    /// </summary>
    public static IReadOnlyList<Keyframe> Parse(ConfigNode node, string key = "key")
    {
        Guard.ThrowIfNull(node);
        Guard.ThrowIfNull(key);

        var keyframes = new List<Keyframe>();
        foreach (var pair in node.Pairs)
        {
            if (pair.Key != key)
                continue;

            var fields = pair.Value.Split(
                (char[]?)null, // any whitespace run, per docs/01 §6 (space-separated curve fields)
                StringSplitOptions.RemoveEmptyEntries);

            switch (fields.Length)
            {
                case 2:
                    keyframes.Add(Keyframe.Implicit(
                        ParseDouble(fields[0], node.Name, pair.Value),
                        ParseDouble(fields[1], node.Name, pair.Value)));
                    break;
                case 4:
                    keyframes.Add(Keyframe.Explicit(
                        ParseDouble(fields[0], node.Name, pair.Value),
                        ParseDouble(fields[1], node.Name, pair.Value),
                        ParseDouble(fields[2], node.Name, pair.Value),
                        ParseDouble(fields[3], node.Name, pair.Value)));
                    break;
                default:
                    throw new InvalidOperationException(
                        $"Curve node '{node.Name}': '{key}' line has {fields.Length} fields " +
                        $"(expected 2 or 4): '{pair.Value}'.");
            }
        }

        return keyframes;
    }

    private static double ParseDouble(string raw, string nodeName, string line)
    {
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            throw new InvalidOperationException(
                $"Curve node '{nodeName}': non-numeric field '{raw}' in '{line}'.");
        return value;
    }
}
