// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Selecting a part's variant in the editor (plan 380). One call applies everything a variant changes that the draft owns: the saved selection (the <c>selectedVariant</c>
/// a craft keeps; the part's default is kept as "none", as the stock files do), the mass delta, and the attach nodes a variant moves (the children that hang on a moved
/// node, and the part itself when the node it hangs by moved, follow). The symmetry set takes the same choice. Which objects are shown and which textures are drawn is the
/// head's, from the same selection (<see cref="PartVariantsData.Active"/> through <see cref="PartVariantsEntry.Active"/>).
/// </summary>
public static class EditorVariantRules
{
    private const double MovedEpsilonMetres = 1e-9;

    /// <summary>The variant a draft entry is built in: its saved selection, else the part's default. Null for a part with no variants.</summary>
    public static PartVariant? ActiveOf(EditorAssemblyDraft draft, string entryId, PartDefinition part)
    {
        Guard.ThrowIfNull(draft);
        Guard.ThrowIfNull(part);
        if (part.Variants is not { } variants || !draft.TryGetEntry(entryId, out var entry))
            return null;
        return variants.Active(entry.LaunchSettings?.SelectedVariant);
    }

    /// <summary>
    /// Selects variant <paramref name="variantName"/> (a <c>VARIANT</c>'s name, or <see cref="PartVariantsEntry.BaseName"/> for the implicit base) for the entry and its
    /// symmetry set. Returns null when it ran, else why not.
    /// </summary>
    public static string? Select(EditorAssemblyDraft draft, string entryId, PartDefinition part, string variantName)
    {
        Guard.ThrowIfNull(draft);
        Guard.ThrowIfNull(part);
        if (!draft.TryGetEntry(entryId, out _))
            return "no such part in the draft";
        if (part.Variants is not { } variants)
            return "the part has no variants";
        var wanted = variantName.Trim();
        var known = (string.Equals(wanted, PartVariantsEntry.BaseName, StringComparison.Ordinal) && variants.HasBase) || variants.IndexOf(wanted) >= 0;
        if (!known)
            return "the part has no variant " + wanted;
        var saved = variants.SavedNameFor(wanted);
        var massDelta = variants.Active(wanted).MassDeltaTonnes;
        var newDef = part.WithVariant(saved);

        // Work out every member's node moves before the selection changes (each member's own old variant, though the set is normally one).
        var members = draft.GetGroupMembers(entryId);
        var moves = new List<(EditorAssemblyDraftEntry Member, Quat Rotation, List<(string Key, Vec3 Delta)> Moved)>();
        foreach (var m in members)
        {
            var oldDef = part.WithVariant(m.LaunchSettings?.SelectedVariant);
            var moved = new List<(string, Vec3)>();
            var oldNodes = oldDef.GetAttachmentNodes();
            foreach (var node in newDef.GetAttachmentNodes())
            {
                foreach (var old in oldNodes)
                {
                    if (!string.Equals(old.Key, node.Key, StringComparison.Ordinal))
                        continue;
                    var delta = EditorPlacement.Position(node) - EditorPlacement.Position(old);
                    if (delta.Magnitude > MovedEpsilonMetres)
                        moved.Add((node.Key, delta));
                    break;
                }
            }
            moves.Add((m, m.AssemblyPose.Rotation, moved));
        }

        draft.UpdateLaunchSettings(entryId, s => s.WithSelectedVariant(saved));
        foreach (var m in members)
        {
            if (EditorB9Rules.BoundPart(draft, m.EntryId, part).MassTonnes is double own) // plan 678: a part switch's subtype is part of the part's own mass
                draft.SetEntryMass(m.EntryId, own + massDelta);
        }

        foreach (var (member, rotation, moved) in moves)
        {
            foreach (var (key, delta) in moved)
            {
                var world = rotation.Rotate(delta);
                // The node the part hangs by moved: the part and what is below it follow, so the two nodes still meet.
                if (string.Equals(member.ChildNodeKey, key, StringComparison.Ordinal) && member.ParentEntryId is not null)
                    draft.TranslateSubtree(member.EntryId, world * -1.0);
                // A node something hangs on moved: that something follows.
                foreach (var child in draft.Entries.ToArray())
                {
                    if (string.Equals(child.ParentEntryId, member.EntryId, StringComparison.Ordinal)
                        && string.Equals(child.ParentNodeKey, key, StringComparison.Ordinal))
                        draft.TranslateSubtree(child.EntryId, world);
                }
            }
        }
        return null;
    }
}
