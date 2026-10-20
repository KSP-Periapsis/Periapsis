// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Craft;

/// <summary>
/// A frozen copy of everything a player's edit can change in an <see cref="EditorAssemblyDraft"/> (plan 393): the entries (poses, parents, nodes, symmetry groups, stages, launch settings with
/// their action groups and variants), the symmetry groups' methods, the id counters, the stage count and the craft's flag. The hangar tool, the symmetry bar's method and count and the surface
/// snap are the player's tool settings, not the craft, and are not part of it. It is what the editor's undo and redo (<see cref="EditorDraftHistory"/>) keep.
/// </summary>
public sealed class EditorDraftState
{
    internal EditorDraftState(
        EditorAssemblyDraftEntry[] entries, KeyValuePair<string, EditorSymmetryMethod>[] groups, int nextEntryId, int nextGroupId, int stageCount, string? missionFlag)
    {
        Entries = entries;
        Groups = groups;
        NextEntryId = nextEntryId;
        NextGroupId = nextGroupId;
        StageCount = stageCount;
        MissionFlag = missionFlag;
    }

    internal EditorAssemblyDraftEntry[] Entries { get; }

    /// <summary>Plan 409: the draft and its <see cref="EditorAssemblyDraft.Version"/> when the draft was last known equal to this state; equal versions answer <see cref="EditorAssemblyDraft.MatchesState"/> without comparing the parts.</summary>
    internal EditorAssemblyDraft? Owner { get; set; }

    internal int OwnerVersion { get; set; }

    internal KeyValuePair<string, EditorSymmetryMethod>[] Groups { get; }

    internal int NextEntryId { get; }

    internal int NextGroupId { get; }

    internal int StageCount { get; }

    internal string? MissionFlag { get; }

    /// <summary>How many parts the state holds.</summary>
    public int EntryCount => Entries.Length;

    /// <summary>The entry ids in order (a head tells a structural change, which moves the crew seats' part indices, from a setting).</summary>
    public IEnumerable<string> EntryIds => Entries.Select(e => e.EntryId);
}

public sealed partial class EditorAssemblyDraft
{
    /// <summary>A frozen copy of the craft part of the draft (plan 393). The entries are immutable records, so the copy is the list's array.</summary>
    public EditorDraftState CaptureState() =>
        new(_entries.ToArray(), _groupSymmetryMethods.ToArray(), _nextEntryId, _nextGroupId, _stageCount, MissionFlag) { Owner = this, OwnerVersion = Version };

    /// <summary>Puts the draft back to a captured state, in place (every head holds this object). The tool settings are left as the player has them.</summary>
    public void RestoreState(EditorDraftState state)
    {
        Guard.ThrowIfNull(state);
        _entries.Clear();
        _entries.AddRange(state.Entries);
        _groupSymmetryMethods.Clear();
        foreach (var pair in state.Groups)
            _groupSymmetryMethods[pair.Key] = pair.Value;
        _nextEntryId = state.NextEntryId;
        _nextGroupId = state.NextGroupId;
        _stageCount = state.StageCount;
        MissionFlag = state.MissionFlag;
        ++_stateVersion;
    }

    /// <summary>True when the draft is exactly the captured state (no allocation, so a head can poll it every frame).</summary>
    public bool MatchesState(EditorDraftState state)
    {
        Guard.ThrowIfNull(state);
        if (ReferenceEquals(state.Owner, this) && state.OwnerVersion == Version)
            return true;
        if (MatchesStateSlow(state))
        {
            state.Owner = this;
            state.OwnerVersion = Version;
            return true;
        }
        return false;
    }

    private bool MatchesStateSlow(EditorDraftState state)
    {
        if (_entries.Count != state.Entries.Length || _stageCount != state.StageCount || _groupSymmetryMethods.Count != state.Groups.Length
            || _nextEntryId != state.NextEntryId || _nextGroupId != state.NextGroupId
            || !string.Equals(MissionFlag, state.MissionFlag, StringComparison.Ordinal))
            return false;
        foreach (var pair in state.Groups)
        {
            if (!_groupSymmetryMethods.TryGetValue(pair.Key, out var method) || method != pair.Value)
                return false;
        }
        for (var i = 0; i < state.Entries.Length; i++)
        {
            if (!_entries[i].Equals(state.Entries[i]))
                return false;
        }
        return true;
    }
}
