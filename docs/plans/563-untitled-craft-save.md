# 563 - Untitled craft is not saved

Owner report 2026-10-23: the editor saved an untitled ship. The original refuses.

## Plan
- `EditorCraftFiles.IsUntitled(name)` (sim): empty, blank, "Untitled Ship" or "Untitled Space Craft" (case-insensitive, trimmed).
- `VesselEditor.Save` refuses such a name before writing: timed note "Name the craft before saving it." and focus in the name field. Launch is unchanged (allowed).
- Test: `UntitledCraftSaveTests`.

## Outcome
Implemented as above; sim tests and godot build pass (see merge commit).
