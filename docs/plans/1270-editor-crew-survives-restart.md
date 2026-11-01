# 1270 The editor's crew and saved-file identity survive a restart

## Problem

Owner, 2026-11-01: after a restart and back into the VAB, the crew window was reset. The craft: a probe core, the Mobile Processing Lab (2 seats, two named scientists chosen) and a 4-seat hitchhiker can (all seats set Empty). Both came back as the default fill. In the same session Save asked "Overwrite the craft?" (plan 1180) for the craft's own file.

## Root cause

Plan 832 kept the crew choice in memory (`EditorCrewAssignment`, per part index) and in the revert record. Neither is on disk for the building's own craft. A restart loads the craft from `autosave-<VAB|SPH>.craft` (`RestoreAutosave` -> `LoadFile`), which resets the crew (`_crew.Reset()`), and `LoadFile(path)` gets no `savedPath`, so `_savedPath`/`_savedName` (the "file this craft was loaded from or last saved as") were null: `RequestSave` then saw an existing file that was not "its own". Both are the same lost editor state. Every part with seats counts (the lab and the can are not command pods; the code makes no difference). The crew window itself is fine for a craft with no seats ("No part of this craft has seats."); its position is kept by the window layout store.

The original keeps no crew in the `.craft` file either, so the state goes in a file beside the autosave, not into the craft file.

## Change

- `sim/Craft/EditorCrewFile.cs`: `autosave-<VAB|SPH>.crew`, one `partN=a,b,(empty),(default)` line per crewed part (the manifest's own text form) plus `savedPath=` and `savedName=`. Deleted when there is neither.
- `VesselEditor`: `WriteAutosave`, `Launch` and `Save` write it (Save also refreshes the autosave so a quit right after loses nothing). `RestoreAutosave` builds the crew assignment from the game's roster (the constructor's is the default roster, which would drop every named person), restores the manifest (a person gone or seated twice falls back to the default fill, as plan 832), and restores `_savedPath`/`_savedName` when the file still exists in the game's Ships folder and the restored name equals the saved name.
- `EditorCraftFiles.SaveNeedsOverwriteConfirm(target, savedPath)`: the plan 1180 rule as a pure function (`RequestSave` uses it). Clear still sets no saved path, so the question still appears after Clear and for another craft over an existing name.

## Outcome

`EditorCrewRestartTests` (5): lab with two named scientists restored after a fresh load; hitchhiker can with 4 Empty seats plus the lab's two names restored together; a gone scientist falls back to the default fill; no crew and no identity deletes the file; saved identity survives and the confirm rule (own file no, after Clear yes, other craft yes, new name no). `CrewManifestSurvivesRevertTests`, `EditorCraftFilesTests` pass. Godot head builds, 0 warnings. No harness scenario was run (no editor harness drives a restart; the head wiring is a few lines and is covered by the build).

Follow-up: a crew choice alone marks the autosave dirty (`EditorChangeWatch` on `EditorCrewAssignment.Version`, read by `TickAutosave`), and the editor writes the autosave and crew file when the tree exits or the window close is requested while it is active (`EditorChangeWatchTests`).
