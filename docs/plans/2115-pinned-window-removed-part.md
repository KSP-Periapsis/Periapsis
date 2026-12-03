# Plan 2115: a part window closes when its part leaves the craft

**Status:** done on branch `2115-pinned-window-removed-part` (from `experimental-native-modssupport`), not merged, not pushed.

## Problem

Owner, 2026-11-30, in game (editor): "a pinned window for a part that is removed from the editor still stays." A part's window (right click) can be pinned so a
click on empty space does not close it. After the part was deleted, picked up or taken away with its parent, the window stayed open on a part that is not
in the craft. The original game closes it.

## Cause

`EditorPartWindows` already had the right rule (`RefreshNow` closes the window of an entry the draft no longer holds, pinned or not), but nothing in the
editor called it on a draft change. Only undo, redo, load, new and clear closed windows, and then all of them (`CloseAll`). A click on a part (pick-up, which
takes the part, its branch and its symmetry set out of the draft), a delete (the hand dropped on the parts list) and a branch moved with its parent all go
through `EditorPlacementController.DraftChanged` and never reached the windows. `origin/main` has the same code, so the bug is on `main` too (read from
`origin/main`: `OnDraftChanged` there does not touch `_partWindows`, and `RefreshNow` is only called from the windows' own handlers).

## Change

- `godot/Scripts/Ui/EditorPartWindows.cs`: `CloseRemoved()` closes the window of every entry the draft no longer holds (an id lookup per open window, no model
  rebuild, so it is cheap on every draft change) and hides the KAL window when its part is gone.
- `godot/Scripts/Editor/VesselEditor.cs`: `OnDraftChanged` (placement and gizmo changes) calls it first.
- Check: `-harness editor-fixes -geartwin partwindows` (`Editor/EditorCheck.PartWindows.cs`).

A part picked up into the hand and put back keeps its entry id, but its window is closed while it is in the hand and stays closed when the part lands again
(also for a cancel that restores it). That is the original game's behaviour, and the window of a part in the hand would show a part that is not in the craft.

## Paths covered

| Way a part leaves | Result |
|---|---|
| click takes a part with its symmetry set | partners' windows close, others stay |
| click takes a part with its branch (subtree) | all windows of the branch close |
| cancel puts the part back | windows stay closed |
| delete (hand dropped on the parts list) | closed (already closed at pick-up) |
| undo, redo, load, new, clear | all windows close (existing `CloseAll`) |

## Outcome

`-harness editor-fixes -geartwin partwindows`: pod, big tank and three small tanks (one Radial set), all five windows pinned. With the change: 0 failures
(pick of a set, pick of a branch, cancel, delete, undo, redo, clear). With the call removed (negative control): 4 failures (symmetry-set-picked,
cancel-keeps-closed, subtree-picked, deleted), the bug reproduced.

## Open

- A pinned window that is open while the part is carried by the hand is not reopened on drop; the player right clicks it again.
- Undo and redo close every window, not only the removed parts' (existing behaviour, left as it is).
