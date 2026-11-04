// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Craft;

public sealed partial class EditorAssemblyDraft
{
    /// <summary>
    /// Why a part cannot become the root, or null when it can (plan 393): it is not in the draft, it already is the root, it is not connected to the root (a parked part), or it is a fuel
    /// line or strut (a compound part reaches across the craft and cannot carry it).
    /// </summary>
    public string? WhyNotRoot(string entryId, Func<string, PartDefinition?>? definition = null)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        var index = IndexOf(entryId);
        if (index < 0)
            return "That part is not on the craft.";
        if (index == 0)
            return "That part already is the root.";
        if (!IsConnectedToRoot(entryId))
            return "That part is not attached to the craft: attach it first.";
        if (_entries[index].LinkTargetEntryId is not null || _entries[index].LinkedMesh is not null)
            return "A fuel line or strut cannot be the root.";
        if (definition is not null && definition(_entries[index].PartName) is { AllowRoot: false })
            return WhyNotFirstPart;
        return null;
    }

    /// <summary>Plan 1475: the refusal for a part whose <c>attachRules</c> allowRoot field is 0 (a landing gear) as the first part or the new root; the original game's wording.</summary>
    public static string WhyNotFirstPart => Periapsis.Data.Localization.OwnText.Get("#PERI_ed_cannot_be_the_first_part");

    /// <summary>
    /// Makes <paramref name="newRootId"/> the root of the craft (plan 393, the stock editor's Re-root tool). The tree is re-parented along the path from the old root: each part on it becomes the
    /// child of the part that was its child, the node the child hung on (<see cref="EditorAssemblyDraftEntry.ParentNodeKey"/>) and the node the parent hung by
    /// (<see cref="EditorAssemblyDraftEntry.ChildNodeKey"/>) trade places, and the new root has no parent. Every part keeps its assembly pose, symmetry group, stage and settings; only the links change, so the craft does
    /// not move. The offset a part had from where its node mate puts it is kept across the reversed link (<see cref="EditorAssemblyDraftEntry.NaturalAssemblyPose"/>), so the offset limit of Move means the same. The
    /// entries are put in the order a saved file loads them (the root first, then breadth first, children in their old order), parked parts last. False, changing nothing, when
    /// <see cref="WhyNotRoot"/> gives a reason.
    /// </summary>
    public bool ReRoot(string newRootId, Func<string, PartDefinition?>? definition = null)
    {
        if (WhyNotRoot(newRootId, definition) is not null)
            return false;

        // The chain from the old root down to the new one: chain[0] is the root, each next part is a child of the one before.
        var chain = new List<string>();
        for (var id = newRootId; id is not null;)
        {
            chain.Add(id);
            id = _entries[IndexOf(id)].ParentEntryId;
        }
        chain.Reverse();

        // The new links, worked out before any entry is written (each reads its child's old link).
        var changes = new Dictionary<string, EditorAssemblyDraftEntry>(StringComparer.Ordinal);
        for (var j = 0; j < chain.Count - 1; j++)
        {
            var parent = _entries[IndexOf(chain[j])];
            var child = _entries[IndexOf(chain[j + 1])];
            // The child sat `offset` away from where its node mate puts it; the parent, now the child, sits that far on the other side.
            var offset = child.NaturalAssemblyPose is { } childNatural ? child.AssemblyPose.Position - childNatural.Position : Vec3.Zero;
            changes[parent.EntryId] = parent with
            {
                ParentEntryId = child.EntryId,
                ParentNodeKey = child.ChildNodeKey,
                ChildNodeKey = child.ParentNodeKey,
                NaturalAssemblyPose = new Pose(parent.AssemblyPose.Position + offset, parent.AssemblyPose.Rotation),
            };
        }
        var newRoot = _entries[IndexOf(newRootId)];
        changes[newRootId] = newRoot with { ParentEntryId = null, ParentNodeKey = null, ChildNodeKey = null };
        for (var i = 0; i < _entries.Count; i++)
        {
            if (changes.TryGetValue(_entries[i].EntryId, out var changed))
                _entries[i] = changed;
        }

        // The order a saved file loads in: the root, then breadth first with each part's children in their old order; parked parts keep their relative order after them.
        var children = new Dictionary<string, List<EditorAssemblyDraftEntry>>(StringComparer.Ordinal);
        foreach (var e in _entries)
        {
            if (e.ParentEntryId is null)
                continue;
            if (!children.TryGetValue(e.ParentEntryId, out var list))
                children[e.ParentEntryId] = list = new List<EditorAssemblyDraftEntry>();
            list.Add(e);
        }
        var ordered = new List<EditorAssemblyDraftEntry> { _entries[IndexOf(newRootId)] };
        var seen = new HashSet<string>(StringComparer.Ordinal) { newRootId };
        for (var next = 0; next < ordered.Count; next++)
        {
            if (!children.TryGetValue(ordered[next].EntryId, out var list))
                continue;
            foreach (var child in list)
            {
                if (seen.Add(child.EntryId))
                    ordered.Add(child);
            }
        }
        foreach (var e in _entries)
        {
            if (seen.Add(e.EntryId))
                ordered.Add(e);
        }
        _entries.Clear();
        _entries.AddRange(ordered);
        return true;
    }
}
