// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Choosing the mount layout of a placed part with a <c>ModuleDynamicNodes</c> (plan 753: the engine plates' Single, Double, Triple, Quad, 4x1, 6x1 and 8x1 layouts, a rotor's rings). The choice lives in the
/// entry's kept <c>ModuleDynamicNodes</c> node (<c>NodeSetIdx</c>, <see cref="DynamicNodesData.WithSavedIndex"/>), where the craft file keeps it, so a save writes it and a launch binds it. Only the chosen set's
/// mesh is drawn and only its nodes are offered; a part mounted on a node the new layout does not offer keeps the old layout (the choice is refused, as the part would be left hanging on nothing).
/// </summary>
public static class EditorNodeSetRules
{
    /// <summary>The set an entry is built in: its saved <c>NodeSetIdx</c>, else the first. Zero for a part with no sets.</summary>
    public static int ActiveIndexOf(EditorAssemblyDraft draft, string entryId, PartDefinition part)
    {
        Guard.ThrowIfNull(draft);
        Guard.ThrowIfNull(part);
        if (DynamicNodesData.ReadPart(part) is not { } sets)
            return 0;
        return draft.TryGetEntry(entryId, out var entry) && DynamicNodesData.SavedIndex(entry.KeptModules ?? Array.Empty<Periapsis.Data.Config.ConfigNode>()) is { } saved ? sets.Clamp(saved) : 0;
    }

    /// <summary>
    /// Sets the layout of the entry and its symmetry set to the set at <paramref name="setIndex"/>. Returns null when it ran, else why not (no such set, or a part is mounted on a node the layout hides).
    /// </summary>
    public static string? Select(EditorAssemblyDraft draft, string entryId, PartDefinition part, int setIndex)
    {
        Guard.ThrowIfNull(draft);
        Guard.ThrowIfNull(part);
        if (!draft.TryGetEntry(entryId, out _))
            return "no such part in the draft";
        if (DynamicNodesData.ReadPart(part) is not { } sets)
            return "the part has no mount layouts";
        if (setIndex < 0 || setIndex >= sets.Sets.Count)
            return "the part has no mount layout " + setIndex;
        var members = draft.GetGroupMembers(entryId);
        foreach (var member in members)
        {
            var offered = new HashSet<string>(sets.NodesOf(setIndex).Select(b => "node_stack_" + b.Name), StringComparer.Ordinal);
            var all = new HashSet<string>(sets.Blocks.Select(b => "node_stack_" + b.Name), StringComparer.Ordinal);
            foreach (var child in draft.Entries)
                if (string.Equals(child.ParentEntryId, member.EntryId, StringComparison.Ordinal) && child.ParentNodeKey is { } key && all.Contains(key) && !offered.Contains(key))
                    return "a part is mounted on " + key.Substring("node_stack_".Length) + ", which the " + sets.Sets[setIndex].DisplayText + " layout does not have: remove it first";
        }
        foreach (var member in members)
            draft.SetKeptModules(member.EntryId, DynamicNodesData.WithSavedIndex(member.KeptModules, setIndex));
        return null;
    }
}
