// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Craft;

public sealed partial class EditorAssemblyDraft
{
    /// <summary>
    /// Plan 751: a new draft of the entry <paramref name="entryId"/> and everything attached beneath it, the entry re-rooted (no parent, no symmetry set: only this side of a set is kept, owner decision),
    /// in the building's own frame. Entry ids, poses (the source craft's frame, not re-centred) and the stage numbers are kept as they are, not renumbered from 0; a symmetry set that still has
    /// two members inside the branch is kept, a fuel line or strut that reaches a part outside the branch is left out. This draft is not changed. Empty draft when the id is unknown.
    /// </summary>
    public EditorAssemblyDraft ExtractBranch(string entryId)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        var copy = new EditorAssemblyDraft(_facility) { _nextEntryId = _nextEntryId, _nextGroupId = _nextGroupId };
        var subtree = GetSubtree(entryId);
        if (subtree.Count == 0)
            return copy;

        var inside = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in subtree)
            inside.Add(e.EntryId);

        // A line whose far end stays behind is not carried (its end would reach nothing).
        var kept = new List<EditorAssemblyDraftEntry>(subtree.Count);
        for (var i = 0; i < subtree.Count; i++)
        {
            var e = subtree[i];
            if (i > 0 && e.LinkTargetEntryId is { } target && !inside.Contains(target))
                continue;
            kept.Add(e);
        }

        var groupCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 1; i < kept.Count; i++)
        {
            if (kept[i].SymmetryGroupId is { Length: > 0 } g)
                groupCounts[g] = groupCounts.GetValueOrDefault(g) + 1;
        }

        var maxStage = -1;
        for (var i = 0; i < kept.Count; i++)
        {
            var e = kept[i];
            e = i == 0
                ? e with { ParentEntryId = null, ParentNodeKey = null, ChildNodeKey = null, SymmetryGroupId = null }
                : e.SymmetryGroupId is { Length: > 0 } g && groupCounts.GetValueOrDefault(g) < 2 ? e with { SymmetryGroupId = null } : e;
            if (e.Stage is int s && s > maxStage)
                maxStage = s;
            if (e.SymmetryGroupId is { Length: > 0 } kept2 && _groupSymmetryMethods.TryGetValue(kept2, out var method))
                copy._groupSymmetryMethods[kept2] = method;
            copy._entries.Add(e);
        }

        copy._stageCount = maxStage + 1;
        ++copy._stateVersion;
        return copy;
    }

    /// <summary>Plan 751: sets the symmetry method (Mirror or Radial) of an existing group (a branch carried from a file made its sets again under the building's current tool method). A no-op for an unknown or empty group id.</summary>
    public void SetGroupMethod(string groupId, EditorSymmetryMethod method)
    {
        if (string.IsNullOrEmpty(groupId))
            return;
        foreach (var e in _entries)
        {
            if (string.Equals(e.SymmetryGroupId, groupId, StringComparison.Ordinal))
            {
                _groupSymmetryMethods[groupId] = method;
                ++_stateVersion;
                return;
            }
        }
    }

    /// <summary>
    /// Plan 751: removes the empty stage slots from <paramref name="fromStage"/> up (the slots a merged subassembly's stage numbers opened between the craft's own top and its own numbers), closing the gaps.
    /// The craft's own slots below <paramref name="fromStage"/> (an empty row the player added) stay.
    /// </summary>
    public void RemoveEmptyStagesFrom(int fromStage)
    {
        for (var stage = _stageCount - 1; stage >= System.Math.Max(0, fromStage); stage--)
        {
            var used = false;
            foreach (var e in _entries)
            {
                if (e.Stage == stage)
                {
                    used = true;
                    break;
                }
            }
            if (!used)
                RemoveStage(stage);
        }
    }
}
