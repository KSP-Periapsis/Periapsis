// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Craft;

/// <summary>
/// The editor's undo and redo (plan 393): a line of frozen draft states with a cursor on the current one. A head calls <see cref="Commit"/> once a change is finished (a part placed, a drag released, a
/// setting chosen); it records the draft as a new state only when it differs from the current one, and drops the redo side. <see cref="Undo"/> and <see cref="Redo"/> move the cursor and hand back
/// the state to restore. At most <see cref="MaxSteps"/> steps are kept: the oldest state goes when the line is longer.
/// </summary>
public sealed class EditorDraftHistory
{
    /// <summary>How many undo steps are kept (owner request: about 50).</summary>
    public const int MaxSteps = 50;

    private readonly List<EditorDraftState> _states = new();
    private int _index = -1;

    /// <summary>Starts the line again at the draft as it is now (a craft loaded or a new editor): nothing to undo or redo.</summary>
    public void Reset(EditorAssemblyDraft draft)
    {
        _states.Clear();
        _states.Add(draft.CaptureState());
        _index = 0;
    }

    /// <summary>How many steps back there are.</summary>
    public int UndoDepth => System.Math.Max(0, _index);

    /// <summary>How many steps forward there are.</summary>
    public int RedoDepth => _index < 0 ? 0 : _states.Count - 1 - _index;

    /// <summary>True when <see cref="Undo"/> has a state to go back to.</summary>
    public bool CanUndo => UndoDepth > 0;

    /// <summary>True when <see cref="Redo"/> has a state to go forward to.</summary>
    public bool CanRedo => RedoDepth > 0;

    /// <summary>True when the draft is the state the cursor is on (nothing to record).</summary>
    public bool IsCurrent(EditorAssemblyDraft draft) => _index >= 0 && draft.MatchesState(_states[_index]);

    /// <summary>Records the draft as the next state when it differs from the current one (the redo side is dropped). True when a state was recorded.</summary>
    public bool Commit(EditorAssemblyDraft draft)
    {
        if (_index < 0)
        {
            Reset(draft);
            return false;
        }
        if (IsCurrent(draft))
            return false;
        _states.RemoveRange(_index + 1, _states.Count - _index - 1);
        _states.Add(draft.CaptureState());
        _index = _states.Count - 1;
        if (_states.Count > MaxSteps + 1)
        {
            _states.RemoveAt(0);
            _index--;
        }
        return true;
    }

    /// <summary>The state one step back (the cursor moves), or null at the start of the line.</summary>
    public EditorDraftState? Undo() => CanUndo ? _states[--_index] : null;

    /// <summary>The state one step forward (the cursor moves), or null at the end of the line.</summary>
    public EditorDraftState? Redo() => CanRedo ? _states[++_index] : null;
}
