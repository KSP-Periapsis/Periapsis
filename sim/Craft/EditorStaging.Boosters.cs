// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Plan 411: engines and boosters fire first, and a decoupler fires in a later stage than every engine it carries (the parts below it in the tree), outer
/// decouplers before inner ones. Only parts auto-staged in the call are moved; a loaded or hand-arranged craft keeps its staging.
/// </summary>
public sealed partial class EditorStaging
{
    /// <summary>
    /// 1. An engine with no decoupler below it (a booster, or the core engine of a craft that carries boosters) lights in the first stage, joining the
    /// top stage when that holds only engines, else a new one. 2. A decoupler that would fire with or before something it carries or drops (an engine or
    /// a decoupler below it) moves to a new stage just after the earliest of those.
    /// </summary>
    private void OrderBoostersAndDecouplers(EditorAssemblyDraft draft, HashSet<string> fresh)
    {
        if (fresh.Count == 0)
            return;
        var children = new Dictionary<string, List<EditorAssemblyDraftEntry>>(StringComparer.Ordinal);
        foreach (var e in draft.Entries)
        {
            if (e.ParentEntryId is null)
                continue;
            if (!children.TryGetValue(e.ParentEntryId, out var list))
                children[e.ParentEntryId] = list = new List<EditorAssemblyDraftEntry>();
            list.Add(e);
        }

        List<EditorAssemblyDraftEntry> Subtree(string id, bool stackOnly = false)
        {
            var result = new List<EditorAssemblyDraftEntry>();
            var stack = new Stack<string>();
            stack.Push(id);
            while (stack.Count > 0)
            {
                if (!children.TryGetValue(stack.Pop(), out var kids))
                    continue;
                foreach (var k in kids)
                {
                    if (stackOnly && (k.ParentNodeKey is null || AttachmentNode.IsSurfaceKey(k.ParentNodeKey)))
                        continue;
                    result.Add(k);
                    stack.Push(k.EntryId);
                }
            }
            return result;
        }

        // 1. Engines first.
        var bottom = new List<EditorAssemblyDraftEntry>();
        foreach (var e in draft.Entries)
        {
            if (!fresh.Contains(e.EntryId) || e.Stage is null || !IsEngineEntry(e))
                continue;
            // A decoupler hung on the engine's own stack node means an upper-stage engine (it lights as that stack is dropped); one on its surface is a booster's.
            if (!Subtree(e.EntryId, stackOnly: true).Any(IsDecouplerEntry))
                bottom.Add(e);
        }
        if (bottom.Count > 0)
        {
            var top = draft.StageCount - 1;
            var topIsEnginesOnly = top >= 0
                && draft.Entries.Where(e => e.Stage == top).All(e => IsEngineEntry(e) || IsClampEntry(e)); // plan 1520: a clamp is at home in the launch stage
            var target = topIsEnginesOnly && draft.Entries.Any(e => e.Stage == top) ? top : draft.AddStage();
            var moved = false;
            foreach (var e in bottom)
            {
                if (CurrentStage(draft, e.EntryId) == target)
                    continue;
                draft.AssignStage(e.EntryId, target);
                moved = true;
            }
            if (moved)
                RemoveEmptyStages(draft);
        }

        // 2. Decouplers after what they carry, the outer ones first.
        for (var pass = 0; pass < 32; pass++)
        {
            var changed = false;
            foreach (var d in draft.Entries.Where(e => fresh.Contains(e.EntryId) && e.Stage is not null && IsDecouplerEntry(e)).ToList())
            {
                var dStage = CurrentStage(draft, d.EntryId);
                var earliest = int.MaxValue;
                foreach (var below in Subtree(d.EntryId))
                {
                    if (below.Stage is not int bs || !(IsEngineEntry(below) || IsDecouplerEntry(below)))
                        continue;
                    earliest = System.Math.Min(earliest, bs);
                }
                if (earliest == int.MaxValue || dStage < earliest)
                    continue;
                // Insert a stage at index `earliest` (the old one and the rest shift up) and put the decoupler there.
                var created = draft.AddStage();
                draft.MoveStage(created, earliest);
                draft.AssignStage(d.EntryId, earliest);
                RemoveEmptyStages(draft);
                changed = true;
                break;
            }
            if (!changed)
                break;
        }
    }

    private static void RemoveEmptyStages(EditorAssemblyDraft draft)
    {
        for (var i = draft.StageCount - 1; i >= 0; i--)
        {
            var used = false;
            foreach (var e in draft.Entries)
                if (e.Stage == i)
                {
                    used = true;
                    break;
                }
            if (!used)
                draft.RemoveStage(i);
        }
    }
}
