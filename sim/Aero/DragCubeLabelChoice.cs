// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Aero;

/// <summary>
/// Picks the drag-cube variant label for a part when the requested label is not available (plan 048,
/// Decision 2). Parts with no <c>Default</c> cube would otherwise contribute zero drag; this selects
/// the most appropriate fallback from the labels the part actually ships.
/// </summary>
/// <remarks>
/// <para>Selection order:</para>
/// <list type="number">
///   <item><description><c>Default</c> if present — the common case, no fallback needed.</description></item>
///   <item><description>Known label-set patterns with obvious semantics:
///   <list type="bullet">
///     <item><description><c>Fairing;Clean</c> → <c>Fairing</c> when a part is attached to the
///     node the fairing belongs to (the part definition's <c>ModuleJettison</c>
///     <c>bottomNodeName</c>, default <c>bottom</c>), else <c>Clean</c>. The caller supplies that
///     fact (<see cref="FairingNodeKey"/> names the node); with no caller context, <c>Clean</c>.</description></item>
///     <item><description>Retracted/packed families (any label starting with <c>RETRACTED</c> or
///     <c>PACKED</c>, ignoring case) → the retracted/packed state
///     (deployable parts stowed). Deployment-state-driven selection is out of scope.</description></item>
///   </list></description></item>
///   <item><description>First stored label — the catch-all fallback. Load-time logging reports how
///   many parts fall through to this.</description></item>
/// </list>
/// </remarks>
public static class DragCubeLabelChoice
{
    /// <summary>
    /// Label prefixes that indicate a retracted/packed (stowed) state, matched case-insensitively
    /// against the start of each label.
    /// </summary>
    private static readonly string[] RetractedPrefixes = { "RETRACTED", "PACKED" };

    /// <summary>
    /// Choose the best drag-cube label for a part. Returns the chosen label, or null if the part
    /// has no cubes at all.
    /// </summary>
    /// <param name="fairingNodeOccupied">
    /// True when a part is attached to this part's fairing node (<see cref="FairingNodeKey"/>);
    /// selects <c>Fairing</c> over <c>Clean</c> for a <c>Fairing;Clean</c> part.
    /// </param>
    public static string? ChooseLabel(PartDragCubes partCubes, string preferredLabel, bool fairingNodeOccupied = false)
    {
        Guard.ThrowIfNull(partCubes);
        Guard.ThrowIfNull(preferredLabel);

        if (partCubes.ByLabel.Count == 0)
            return null;

        // 1. Preferred label (usually "Default").
        if (partCubes.ByLabel.ContainsKey(preferredLabel))
            return preferredLabel;

        // 2. Known patterns.
        // Fairing;Clean → Fairing when something hangs off the fairing node, else Clean.
        if (partCubes.ByLabel.ContainsKey("Fairing") && partCubes.ByLabel.ContainsKey("Clean"))
            return fairingNodeOccupied ? "Fairing" : "Clean";

        // Retracted/packed families → the retracted/packed state.
        foreach (var prefix in RetractedPrefixes)
        {
            foreach (var label in partCubes.ByLabel.Keys)
            {
                if (label.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return label;
            }
        }

        // 3. First stored label (catch-all).
        return partCubes.Cubes.Count > 0 ? partCubes.Cubes[0].Label : null;
    }

    /// <summary>
    /// Scan every part in a resolved drag-cube dictionary and report how many fell back to the
    /// first-label catch-all. Returns <c>(fallbackCount, totalCount)</c>.
    /// </summary>
    public static (int FallbackCount, int TotalCount) CountFallbacks(
        IReadOnlyDictionary<string, PartDragCubes> dragCubesByPartName,
        string preferredLabel)
    {
        Guard.ThrowIfNull(dragCubesByPartName);
        var fallback = 0;
        var total = dragCubesByPartName.Count;
        foreach (var kv in dragCubesByPartName)
        {
            var chosen = ChooseLabel(kv.Value, preferredLabel);
            if (chosen is not null
                && !string.Equals(chosen, preferredLabel, StringComparison.Ordinal)
                && !IsKnownFallback(kv.Value, chosen))
                fallback++;
        }
        return (fallback, total);
    }

    /// <summary>
    /// True if the chosen label is a known-pattern fallback (not the catch-all first-label).
    /// </summary>
    private static bool IsKnownFallback(PartDragCubes partCubes, string chosen)
    {
        // Fairing;Clean pair
        if (partCubes.ByLabel.ContainsKey("Fairing") && partCubes.ByLabel.ContainsKey("Clean"))
            return true;

        // Retracted/packed prefix
        foreach (var prefix in RetractedPrefixes)
        {
            if (chosen.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    /// <summary>
    /// One-line load report for Decision 2: how many part entries fell back to their first stored
    /// label, of how many. Null when none did.
    /// </summary>
    public static string? FallbackReport(
        IReadOnlyDictionary<string, PartDragCubes> dragCubesByPartName,
        string preferredLabel)
    {
        var (fallback, total) = CountFallbacks(dragCubesByPartName, preferredLabel);
        return fallback == 0
            ? null
            : $"[drag-cube-label] {fallback} of {total} parts fell back to their first drag-cube label " +
              $"(no '{preferredLabel}' cube and no known label pattern)";
    }

    /// <summary>
    /// The definition key of the node a part's fairing covers: <c>ModuleJettison</c>'s
    /// <c>bottomNodeName</c> mapped to its definition key, else <c>node_stack_bottom</c>.
    /// </summary>
    public static string FairingNodeKey(PartDefinition? definition)
    {
        if (definition is not null)
        {
            foreach (var module in definition.SourceNode.Nodes)
            {
                if (!string.Equals(module.Name, "MODULE", StringComparison.Ordinal))
                    continue;
                var names = module.GetValues("name");
                if (names.Count == 0 || !string.Equals(names[0].Trim(), "ModuleJettison", StringComparison.Ordinal))
                    continue;
                var nodes = module.GetValues("bottomNodeName");
                if (nodes.Count > 0 && !string.IsNullOrWhiteSpace(nodes[0]))
                    return Craft.CraftAssembly.ToDefinitionNodeKey(nodes[0].Trim(), surface: false);
            }
        }
        return "node_stack_bottom";
    }
}
