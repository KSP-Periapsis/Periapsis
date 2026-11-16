// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Craft;

/// <summary>
/// Plan 1736: whether replacing the editor's craft with another (a load of the player's own craft or of a stock craft) would lose work. The craft has unsaved work when it holds
/// parts and is not the state the last Save, load or launch wrote; a craft never saved (<c>savedState</c> null) counts as unsaved. An empty craft has nothing to lose.
/// </summary>
public static class EditorUnsavedWork
{
    /// <param name="draft">The craft in the editor.</param>
    /// <param name="savedState">The craft as the last Save, load or launch wrote it, or null when it was never written.</param>
    public static bool WouldLoseWork(EditorAssemblyDraft draft, EditorDraftState? savedState)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.Entries.Count == 0)
            return false;
        return savedState is null || !draft.MatchesState(savedState);
    }
}
