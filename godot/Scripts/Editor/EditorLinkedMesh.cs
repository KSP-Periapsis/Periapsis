// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;

namespace Periapsis.GodotHead;

/// <summary>
/// Lays the line of a fuel line or strut in the vessel editor (plan 336): the flight head's own <see cref="LinkedMeshNodes"/> (plan 265) on the model under an editor holder,
/// so the editor draws a placed line from its mount to the part it reaches exactly as flight does. A part with no linked mesh is left alone.
/// </summary>
public static class EditorLinkedMesh
{
    /// <summary>
    /// Finds the line nodes under <paramref name="holder"/> (the node <see cref="EditorPartModels.Instance"/> returned), once, in the model's rest pose; null when the part has no
    /// linked mesh. <see cref="LinkedMeshNodes.Apply"/> then poses them from a link, as often as needed (every call starts from the rest pose; capturing again from a posed model would
    /// read the posed numbers as the rest pose).
    /// </summary>
    public static LinkedMeshNodes? Capture(Node3D holder, PartDefinition? definition)
    {
        if (definition is null || holder.GetChildCount() == 0 || holder.GetChild(0) is not Node3D clone)
            return null;
        return LinkedMeshNodes.Capture(clone, definition);
    }

    /// <summary>
    /// The draft entry's line is drawn only while the part it reaches is still in the draft: a line whose far part was picked up or deleted is hidden (it goes for good at the
    /// next change, <see cref="EditorAssemblyDraft.RemoveDanglingLinks"/>), and a line with no target at all is drawn as saved.
    /// </summary>
    public static bool TargetPresent(EditorAssemblyDraft draft, EditorAssemblyDraftEntry entry) =>
        entry.LinkTargetEntryId is not { } target || draft.TryGetEntry(target, out _);
}
