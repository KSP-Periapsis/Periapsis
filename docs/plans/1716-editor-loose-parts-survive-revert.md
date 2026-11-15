# 1716-editor-loose-parts-survive-revert.md — loose parts come back on revert to the building

**Status:** IMPLEMENTED on branch `1716-editor-loose-parts-survive-revert` (2026-11-15). Not yet merged.
**Branch:** `1716-editor-loose-parts-survive-revert`
**Issue:** GitHub KSP-Periapsis/Periapsis#10
**Task doc:** `1716-editor-loose-parts-survive-revert-task.md` (same folder)

## Problem

In the VAB a part is attached, detached and left loose in the workspace (a "ghost" part, not connected to the craft). Launch,
then Revert to VAB: the loose part is gone. Original behaviour: the workspace, loose parts included, comes back on revert to
the building.

Cause: a loose part is editor scratch by design. `EditorAssemblyDraft.CopyConnectedToRoot` leaves it out of the craft file
(a parentless `PART` node makes the file fail to load, and a launch flew it with the craft), so the launch file, the revert
file (`revert.craft`, the craft as launched) and the autosave all drop it. Nothing in the editor's own files stores loose parts:
checked in `EditorAssemblyDraftCraftWriter`, `EditorCraftFiles` (launch, autosave, revert files) and the loader. There is no
existing format to reuse.

## Change

1. **The loose parts are written beside the craft as craft texts, one per loose part.** A loose part and everything hanging under
   it is one group, written the way a subassembly is written (`EditorAssemblyDraft.ExtractBranch` through the shared craft
   writer): poses, stages, settings and symmetry sets as they stand. The craft file itself is unchanged, so no other reader of
   `.craft` files (flight spawn, the Ships list, stock files) sees a new shape.
   - `sim/Craft/EditorLooseParts.cs`: `WriteGroups` (draft to texts) and `Restore` (texts to free entries, fresh ids, stages
     and group methods kept; problems reported rather than dropped silently).
2. **The launch carries them.** `RevertRecord` gets `LooseCraftTexts` (optional, last parameter), saved in the
   `PERIAPSIS_REVERT` node as a `LOOSE` node of base64 `craft` values, so a loaded save can still revert with them. The editor
   reads them at Launch (`VesselEditor.LooseCraftTexts`), `LaunchFromEditor` passes them through `LaunchFromHub` and
   `RecordLaunchForRevert` into `DemoFreePlaySession.RecordLaunch`.
3. **Revert to the building restores them.** `Boot.RevertToEditorOf` loads `revert.craft`, then `VesselEditor.RestoreLooseParts`
   puts the loose parts back at their saved poses (the craft is not touched; the loose parts are appended as free entries, so
   the craft's own part numbering and crew seats are unchanged).
4. **Revert to launch keeps them.** `RevertToLaunchOf` relaunches the craft through `RecordLaunchForRevert`, which keeps the
   record it was given (already the rule, plan 324), so the texts survive for a later revert to the building. The loose parts do
   not fly with the relaunched craft.

## Not in this change (recorded in `docs/plans/known-bugs.md`)

- The building's autosave and the ship file (`.craft`) still drop loose parts. A loose part survives a revert, but not quitting
  the editor and reopening it, nor a save of the craft under a name. Carrying them there needs a sidecar file or a format decision
  and was left out on purpose.

## Acceptance

- Sim (`EditorLoosePartsTests`): a connected draft writes no texts; each loose part with what hangs under it is one text and reads
  back at its pose (1e-4) with its stage; the same texts restored twice give fresh ids; an unreadable text is reported and the rest
  comes back; the texts survive the record's save node.
- Harness `-harness editor-loose` (`godot/Scripts/Harness/Editor/EditorCheck.LooseParts.cs`): attach a tank, pick it off and drop it
  loose, Launch, Revert to VAB: one loose tank, two craft parts, where it was dropped (1e-3 m). Then Launch again, Revert to launch,
  Revert to VAB: the same holds.
- `dotnet build` of the godot head and `Periapsis.sln`: no new warnings.

## Outcome (2026-11-15)

- `EditorLoosePartsTests` and the targeted revert and subassembly classes: 45 of 45 passed.
- `dotnet build Periapsis.sln --no-incremental` and the godot head: 0 warnings, 0 errors.
- Quick tier: Data 1346 of 1346 passed; Sim 6160 passed, 1 skipped (install-free skip), 0 failed.
- `-harness editor-loose`: `"passed": true`, no failures. The loose tank is back after Revert to VAB (1 loose `fuelTank`, 2 craft
  parts, moved 0 m), and again after Launch, Revert to launch, Revert to VAB (same). The harness JSON reports no engine errors (the
  "RID allocations leaked at exit" lines are Godot's exit message, printed in every run).
- Not verified: the harness check was not run against the unfixed code, so it has not been seen to fail before the change. The
  autosave and `.craft` gap is open in `known-bugs.md`.
