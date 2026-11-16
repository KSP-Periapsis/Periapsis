# Plan 1736: loading a stock craft over unsaved work asks first, as every load does

**Status:** done (implemented on branch `1736-unsaved-warning-stock-load`; owner report 2026-11-16)
**Fixes:** nothing in known-bugs (the gap was reported directly by the owner on main).

## Problem
Owner report (2026-11-16, main): in the editor, loading a stock craft over an unsaved craft gives no "unsaved changes" warning, so the work is lost. The owner expects every load of another craft, from the player's own list or the stock list, to ask first when the craft in the editor has unsaved changes.

## Diagnosis
The editor had no unsaved-work check on any load path. The check the owner assumed (for own saved crafts) does not exist:

- `VesselEditor.OpenLoad` (the Load button's craft picker, own and stock tabs alike) set `_picker.Chosen` to call `LoadFile` at once. Nothing asked.
- `VesselEditor.RequestClear` (plan 309) and `RequestSave`'s overwrite question (plan 1180) ask, but they guard Clear and Save, not a load.
- The only unsaved question in the codebase is the game's own (`PauseMenu`, `QuickSave.HasUnsavedProgress`, plan 850), which is about the saved game, not the editor's craft.
- The editor had no record of what the last Save, load or launch wrote, so even a check would have had nothing to compare the draft with.

## Fix
- `sim/Craft/EditorUnsavedWork.WouldLoseWork(draft, savedState)`: pure decision. A craft with parts that is not the state the last write produced loses work; a craft never written (`savedState` null) counts as unsaved; an empty craft has nothing to lose.
- `VesselEditor` keeps `_savedState` (an `EditorDraftState` snapshot, the same one the undo line uses). It is set by Save, by `LoadFile` (so a craft read from a file is saved as read, and so is an autosave restored on entry), by a launch (the craft is written as the revert record), and cleared by Clear (a new craft has never been written).
- `VesselEditor.LoadAfterAsking(load)`: the picker's pick runs through it. With unsaved work it opens the existing `ConfirmDialog` (title "Discard unsaved work?", the body names the loss, the button "Discard and load", Cancel keeps the craft); otherwise the load runs at once. Own and stock crafts share the picker, so they share the check.
- Strings `#PERI_ed_discard_unsaved_q`, `#PERI_ed_unsaved_would_be_lost`, `#PERI_ed_discard_and_load` in all seven `data/Strings/*.cfg`.
- `OpenLoad` is public so the harness can open the picker as the Load button does.

Other load paths checked: `RestoreAutosave` (entering the building) loads only into an empty draft, so there is nothing to lose; the subassembly dialog adds parts, it does not replace the craft; `LoadFile` itself stays unguarded because the autosave restore and the harness call it directly. The revert from flight reopens the craft through the same `LoadFile` on an empty draft.

## Checks
- Unit tests `tests/Periapsis.Sim.Tests/EditorUnsavedWorkTests.cs` (5 tests): empty craft never asks; a never-saved craft asks; a just-saved craft does not; a part added after the save asks; undoing back to the saved state does not. Before the fix the class does not exist, so the file does not compile: the tests cover the decision the fix adds, not a pre-existing behaviour.
- Harness: `-harness editor-unsaved` (`godot/Scripts/Harness/Editor/EditorCheck.Unsaved.cs`): a part placed and never saved, the Load picker's Stock tab, a stock craft picked: the question opens, the draft is unchanged, the screenshot is taken; Cancel keeps the part; picking again and confirming loads the stock craft; a craft just loaded asks nothing.
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Outcome
- Harness `editor-unsaved` (VAB, install `Kerbal Space Program`, quality 0, 1600x900, `--max-fps 30`): passed, 0 failures. The stock craft `AeroEquus` loaded after the confirm (29 parts). The question's text is the one in the screenshot `editor-unsaved-warning.png`.
- Screenshot caveat: the harness places the root with the draft API, which does not redraw the scene, so the status strip reads "0 parts" in the picture while the draft holds one part. The check reads the draft, not the strip.
- The own-craft path shares `LoadAfterAsking` and the picker with the stock path but is not separately exercised in the harness (the stock tab is the one covered).
