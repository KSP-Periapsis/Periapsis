# 832 Crew manifest survives revert, default seats, no-control refusal

**Fixes:** known-bugs entry "Revert to the building resets the crew seat assignments" (removed).

## Problem

1. The editor made a new `EditorCrewAssignment` on every `Enter` and `LoadFile` reset it, so a revert to the building lost the seat choices.
2. The launch manifest listed names only: a seat left on "Default fill" was not in it, so a pod with one Empty and one Default seat launched with nobody.
3. A craft with nobody aboard and no probe core could launch and fly uncontrolled.

## Change

1. The manifest is now per seat: `EditorCrewAssignment.LaunchManifest(draft, capacityOf)` lists, for every crewed part, a name, `(empty)` or `(default)` per seat. It goes through the launch, `RevertRecord` (`CREW` node, same text form) and `CrewAssignment.ApplyManifest` unchanged in shape. `ApplyManifest` seats the default pick (pilots first, then the professions, no tourists, nobody already named) in every `(default)` seat and none in an `(empty)` one; a names-only manifest (an older record) behaves as before.
2. `EditorCrewAssignment.Restore` puts a manifest back (the revert, after `LoadFile`: `Boot.Vessels.RevertToEditorOf` calls `editor.RestoreCrew`); `Adopt` keeps the previous choices when the editor is entered again (a person no longer eligible goes back to the default fill). `OccupiedByEntryId` (the editor's mass and delta-v) uses the same manifest, so it matches the launch.
3. `VesselEditor.Launch` refuses with `EditorCrewAssignment.LaunchRefusal` (no one aboard by the seats as chosen, and no part with `ModuleCommand` minimumCrew 0): the reason goes to the editor's timed status note (a toast-like message, no popup). The hub craft picker and a revert launch are not changed.

## Outcome

`CrewManifestSurvivesRevertTests` (7 tests): Empty + Default launches one person in the default seat; both empty none, both default two; a default seat does not take a person named elsewhere; the choice round-trips through the revert record and `Restore`; `Restore` drops an ineligible name; `Adopt` follows the roster; the refusal fires only with nobody aboard and no probe core. Quick-tier crew tests (`EditorStagingTests`, `Contracts640Tests`, `CrewModelTests`, `Revert324Tests`, `LaunchCrew260Tests`) pass. No screenshots, no harness scenario run.
