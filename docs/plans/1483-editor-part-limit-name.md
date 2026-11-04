# Plan 1483: the part limit is built over like the mass, and the craft name field clears only the default

**Branch:** `1483-editor-part-limit-name`. Owner requests, pre-approved.

## 1. Part count behaves like tonnage

Owner: "Allow building more than the parts allowed to launch with, like we do for tonnage."

Before: the mass was built freely and refused at launch (`FacilityLimitRules.Violations` with the pad's `maxMassTonnes`), but the part count was also a hard stop at placement (`GrowthGuard` in `EditorPlacementController`, `FacilityLimitRules.RefusesGrowth` and `PartLimitNote`, wired in `VesselEditor._Ready`). Every placement or fuel line/strut that took the craft over the building's `maxParts` was undone with a note.

Now: the guard, `RefusesGrowth` and `PartLimitNote` are removed. The limits pill already coloured each figure by `ToneOf` (danger over the limit, warning within a tenth), so the part count shows in the danger colour while over. The launch refusal already listed the part count (`Violations` checks `MaxParts` first: "Cannot launch: 34 parts: the Vehicle Assembly Building (level 1) supports 33. ..."), in the editor and from the hub's craft-file launch, and is unchanged.

## 2. Name field

Owner: a click clears the name field only when it holds the default name of a new craft (`EditorCraftFiles.DefaultNewCraftName`, "Untitled Space Craft"); leaving without typing (focus lost or Escape) restores the previous name; Enter or leaving after typing keeps the new one; any other name only gets the caret.

`EditorTopBar.WireNameField`: on focus entered, remember the text and clear it when `EditorCraftFiles.ClearsOnClick`; any user text change marks it typed; Enter marks it typed and releases focus; Escape releases focus; on focus exited the text becomes `EditorCraftFiles.NameAfterLeaving(previous, current, typed)` (the typed text, or the previous name when nothing was typed or the field is empty). The default name is a code constant, not a Txt key, and no new text is shown, so there is nothing new for the seven languages (the old part-limit note was hard-coded English and is gone).

## 3. Tests and checks

- `Facilities417Tests.The_part_count_is_refused_at_launch_and_never_at_placement` replaces the `RefusesGrowth` and `PartLimitNote` tests.
- `UntitledCraftSaveTests`: `ClearsOnClick` and `NameAfterLeaving`.
- Harness `facilities`: the placement over the limit is allowed (34 parts at a limit of 33), the limits line reads "Parts 34/33" and is over, and Launch is refused with "34 parts: the Vehicle Assembly Building (level 1) supports 33." and spawns nothing. The stale action-groups check (plan 806 opens the mode at level 1) was brought up to date. Passes.
- Harness `editor-tools` (`AddToolsNameField`): a real mouse click (hover, press, release) on the default name clears it; Escape and focus lost put it back; typing `Rk` and Enter keeps it; a click on `Rk` leaves it and Escape keeps it. Passes.
