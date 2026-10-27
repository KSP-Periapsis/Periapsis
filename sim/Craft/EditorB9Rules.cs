// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Switching a placed part's B9 subtype in the editor (plan 678). The choice lives where the craft file keeps it, in the entry's kept <c>ModuleB9PartSwitch</c> node
/// (<c>currentSubtype</c> beside the <c>moduleID</c>, <see cref="B9PartSwitch.WithChoice"/>), so a save writes it and a launch binds it (<c>CraftAssembly.Build</c>). One call
/// sets the choice on the whole symmetry set (the draft's own group path), gives each member the mass of the part in the new subtype (the variant's delta rides on it, as in
/// <see cref="EditorVariantRules"/>) and drops the fills the player set (the tanks are another size or another fuel now: they start at what the subtype gives).
/// The objects shown and the resources are read from <see cref="PartDefinition.WithSavedB9"/> by every consumer.
/// </summary>
public static class EditorB9Rules
{
    /// <summary>The definition of a draft entry as its saved subtypes leave it (the catalogue definition for a part with no switcher).</summary>
    public static PartDefinition BoundPart(EditorAssemblyDraft draft, string entryId, PartDefinition part)
    {
        Guard.ThrowIfNull(draft);
        Guard.ThrowIfNull(part);
        return draft.TryGetEntry(entryId, out var entry) ? part.WithSavedB9(entry.KeptModules) : part;
    }

    /// <summary>The subtype switcher module <paramref name="moduleId"/> of the entry is set to: its saved one, else the module's default; null for an unknown module.</summary>
    public static B9Subtype? ActiveOf(EditorAssemblyDraft draft, string entryId, PartDefinition part, string moduleId)
    {
        var bound = BoundPart(draft, entryId, part);
        if (bound.B9State is not { } state)
            return null;
        foreach (var module in bound.B9Modules)
        {
            if (!string.Equals(module.ModuleId, moduleId, StringComparison.Ordinal))
                continue;
            if (state.Chosen.TryGetValue(module.ModuleId, out var name))
                foreach (var subtype in module.Subtypes)
                    if (string.Equals(subtype.Name, name, StringComparison.Ordinal))
                        return subtype;
        }
        return null;
    }

    /// <summary>
    /// Sets switcher module <paramref name="moduleId"/> of the entry and its symmetry set to the subtype named <paramref name="subtypeName"/> (a <c>SUBTYPE</c>'s <c>name</c>).
    /// Returns null when it ran, else why not.
    /// </summary>
    public static string? Select(EditorAssemblyDraft draft, string entryId, PartDefinition part, string moduleId, string subtypeName)
    {
        Guard.ThrowIfNull(draft);
        Guard.ThrowIfNull(part);
        if (!draft.TryGetEntry(entryId, out _))
            return "no such part in the draft";
        if (part.B9Modules.Count == 0)
            return "the part has no part switch";
        B9SwitchModule? module = null;
        foreach (var candidate in part.B9Modules)
            if (string.Equals(candidate.ModuleId, moduleId, StringComparison.Ordinal))
                module = candidate;
        if (module is null)
            return "the part has no part switch " + moduleId;
        B9Subtype? wanted = null;
        foreach (var subtype in module.Subtypes)
            if (string.Equals(subtype.Name, subtypeName, StringComparison.Ordinal))
                wanted = subtype;
        if (wanted is null)
            return "the part switch " + moduleId + " has no subtype " + subtypeName;

        foreach (var member in draft.GetGroupMembers(entryId))
        {
            var nodes = B9PartSwitch.WithChoice(member.KeptModules, moduleId, wanted);
            draft.SetKeptModules(member.EntryId, nodes);
            var bound = part.WithSavedB9(nodes);
            if (bound.MassTonnes is double own)
            {
                var variantDelta = part.Variants is { } variants ? variants.Active(member.LaunchSettings?.SelectedVariant).MassDeltaTonnes : 0.0;
                draft.SetEntryMass(member.EntryId, own + variantDelta);
            }
        }
        draft.UpdateLaunchSettings(entryId, s => s with { ResourceFills = null });
        return null;
    }
}
