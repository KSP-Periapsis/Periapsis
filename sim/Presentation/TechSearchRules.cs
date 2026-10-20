// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 412: the tech tree window's search. A query is split into words; a node matches when every word occurs in its search text
/// (<see cref="DemoFreePlaySession.BuildTechSearchIndex"/>: its title, id and the names of the parts it unlocks), whatever the case. An empty query matches nothing (no search active).
/// </summary>
public static class TechSearchRules
{
    /// <summary>The ids of the nodes matching <paramref name="query"/>, in the index's order.</summary>
    public static IReadOnlyList<string> Matches(IReadOnlyDictionary<string, string> index, string? query)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(query))
            return result;
        var words = query.ToLowerInvariant().Split(new[] { ' ', '	' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var (id, text) in index)
        {
            var all = true;
            foreach (var word in words)
            {
                if (!text.Contains(word, StringComparison.Ordinal))
                {
                    all = false;
                    break;
                }
            }
            if (all)
                result.Add(id);
        }
        return result;
    }
}
