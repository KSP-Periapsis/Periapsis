// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Craft;

public sealed partial class EditorAssemblyDraft
{
    /// <summary>
    /// Moves the whole craft (plan 393): the root goes to <paramref name="newRootPose"/> and every part connected to it follows rigidly, so each keeps its pose relative to the root. Ids, parents, nodes,
    /// symmetry groups, stages and settings are untouched (a pick-up and re-place of the root would have made new entries and lost the stages and symmetry). Parked parts stay where they are. The offset
    /// poses (<see cref="EditorAssemblyDraftEntry.NaturalAssemblyPose"/>) move with their parts. A no-op for an empty draft.
    /// </summary>
    public void MoveWholeCraft(Pose newRootPose)
    {
        if (_entries.Count == 0)
            return;
        var oldRoot = _entries[0].AssemblyPose;
        var back = oldRoot.Inverse;
        var connected = CollectDescendantIds(_entries[0].EntryId);
        for (var i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            if (!connected.Contains(e.EntryId))
                continue;
            var moved = newRootPose.Compose(back.Compose(e.AssemblyPose));
            var natural = e.NaturalAssemblyPose is { } n ? newRootPose.Compose(back.Compose(n)) : (Pose?)null;
            _entries[i] = e with { AssemblyPose = moved, NaturalAssemblyPose = natural };
        }
    }
}
