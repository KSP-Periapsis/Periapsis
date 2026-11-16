// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Craft;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Plan 1732: the symmetry set of every part of a craft file, read from its <c>sym</c> links (each part names its
/// counterparts; the sets are the transitive closure). Flight carries the set as <see cref="CraftAssemblyPart.SymmetryGroupId"/>
/// so one wheel's steering setting reaches its counterparts, as the original game's symmetry tweakables do.
/// </summary>
public static class CraftSymmetryGroups
{
    /// <summary>
    /// The group id of each part, by index in the craft: <c>sym</c> plus the index of the set's first part; null for a part with
    /// no counterpart. The ids are unique within the craft and stable for a given file.
    /// </summary>
    public static string?[] Of(CraftDocument craft)
    {
        var count = craft.Parts.Count;
        var known = new HashSet<string>(StringComparer.Ordinal);
        var indexByValue = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < count; i++)
        {
            known.Add(craft.Parts[i].PartValue);
            indexByValue.TryAdd(craft.Parts[i].PartValue, i);
        }

        var parent = new int[count];
        for (var i = 0; i < count; i++)
            parent[i] = i;
        var linked = new bool[count];

        for (var i = 0; i < count; i++)
        {
            foreach (var sym in craft.Parts[i].GetValues("sym"))
            {
                if (!indexByValue.TryGetValue(CraftAssembly.OtherInstanceId(sym.Trim(), known), out var j) || j == i)
                    continue;
                linked[i] = true;
                linked[j] = true;
                var a = Find(parent, i);
                var b = Find(parent, j);
                if (a != b)
                    parent[System.Math.Max(a, b)] = System.Math.Min(a, b);
            }
        }

        var ids = new string?[count];
        for (var i = 0; i < count; i++)
            if (linked[i])
                ids[i] = "sym" + Find(parent, i).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return ids;
    }

    private static int Find(int[] parent, int x)
    {
        while (parent[x] != x)
        {
            parent[x] = parent[parent[x]];
            x = parent[x];
        }
        return x;
    }
}
