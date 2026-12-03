// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;

namespace Periapsis.Data.Config;

/// <summary>
/// Plan 1944: whether two config trees hold the same node names, keys and values, in the same order. A stand-in compares its saved field sets this way
/// instead of writing both to text and comparing the text (the text was built for every part every step).
/// </summary>
public static class ConfigNodeEquality
{
    /// <summary>True when <paramref name="a"/> and <paramref name="b"/> hold the same nodes, pair by pair in order (false for a null or another count).</summary>
    public static bool SameNodes(IReadOnlyList<ConfigNode> a, IReadOnlyList<ConfigNode>? b)
    {
        if (b is null || a.Count != b.Count)
            return false;
        for (var i = 0; i < a.Count; i++)
            if (!SameNode(a[i], b[i]))
                return false;
        return true;
    }

    /// <summary>True when the two nodes have the same name and the same children in the same order (pairs by key and value, nodes recursively).</summary>
    public static bool SameNode(ConfigNode a, ConfigNode b)
    {
        if (ReferenceEquals(a, b))
            return true;
        if (!string.Equals(a.Name, b.Name, StringComparison.Ordinal) || a.Children.Count != b.Children.Count)
            return false;
        for (var i = 0; i < a.Children.Count; i++)
        {
            var x = a.Children[i];
            var y = b.Children[i];
            if (x is ConfigPair px)
            {
                if (y is not ConfigPair py || !string.Equals(px.Key, py.Key, StringComparison.Ordinal) || !string.Equals(px.Value, py.Value, StringComparison.Ordinal))
                    return false;
            }
            else if (x is ConfigNode nx)
            {
                if (y is not ConfigNode ny || !SameNode(nx, ny))
                    return false;
            }
            else if (!ReferenceEquals(x, y))
                return false;
        }
        return true;
    }
}
