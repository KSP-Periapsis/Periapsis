# 393-editor-tools.md - Editor undo and redo, Re-root, lifting the whole craft, hover outline, revert keeps the name

**Status:** DONE, Godot head and shared `sim/` (Unity frozen, ADR-017; nothing under `unity/` touched). Owner requests for the VAB and SPH; read plans 276 (editor), 309 (autosave, Clear), 324 (revert), 335 (ghost parts), 353 (selection outline), 375 (action groups), 380 (variants) and 390 (symmetry) first.

## Goal

1. **Undo and redo.** Ctrl+Z undoes, Ctrl+Y and Ctrl+Shift+Z redo (Cmd on a Mac): placing, removing, moving, turning, symmetry changes, action-group assignments, variant switches, staging edits, the flag, Clear and the new Re-root; 50 steps.
2. **Revert to VAB/SPH keeps the craft's name and file**: the craft reopens under the name it was saved with, saving writes over the same file, and its flag, stages and settings are there.
3. **The root lifts the whole craft.** A click on the root with the Place tool takes the whole craft onto the pointer; it can be put down anywhere in the hall (clamped to the hall and the floor); a loaded craft keeps its saved place.
4. **Hover outline**: the part under the cursor is outlined, green on the root and blue on any other, with its symmetry set; the selection outline of plan 353 keeps its colour.
5. **Re-root tool** (as the stock editor): a tool on the strip; a click makes the part the root.

## Findings

- **No undo existed.** Every editor change went straight into the one `EditorAssemblyDraft`; there was no snapshot to go back to. The draft's whole craft part is small and immutable (a list of record structs, the group methods, two id counters, the stage count, the flag), so a frozen copy is cheap.
- **Revert lost the name** because the editor's launch file is always `launch.craft` with ship name "Launch Vehicle", and the revert record (plan 324) kept that name and path; `RevertToEditorOf` mapped "Launch Vehicle" to an empty name field and the saved file was unknown. The record already had `CraftName` and `CraftPath`; only the editor never filled them.
- **The root could not be moved** for two reasons. (a) `PickOff` on the root detached every part, then `FreeHoverPosition` took the plane through the centre of the *remaining* parts, and with none it returns the assembly origin: the ghost snapped to the centre whatever the pointer did. (b) The plane was the editor's depth-locked one (the build axis and the hangar's vertical), so even with an anchor the craft could not move in depth. A loaded craft kept its saved pose (the loader keeps it); the "jump" was the commit at the origin. Worse, a detach and re-place of the whole craft makes new entries: stages and symmetry of the parts below the root were lost (`CommitSubtreeOnto` carries only launch settings). That is the same for any branch pick-up and is not changed here, but the whole craft must not go through it.
- `EditorHangarTool.ReRoot` was "chrome only" and the draft ignored setting it.

## Solution

**Shared `sim/Craft`**
- `EditorAssemblyDraft` is `partial`. `EditorAssemblyDraft.State.cs`: `EditorDraftState` (frozen copy) with `CaptureState`, `RestoreState` (in place: every head holds the draft object) and `MatchesState` (no allocation, so a head can poll it each frame). The tool settings (hangar tool, symmetry method and count, snap) are the player's, not the craft's, and are not part of it.
- `EditorDraftHistory`: a line of states with a cursor; `Commit(draft)` records only a changed draft and drops the redo side; `Undo`/`Redo`; `MaxSteps` = 50 (the oldest state goes).
- `EditorAssemblyDraft.ReRoot(id)` (+ `WhyNotRoot(id)`): re-parents along the path from the old root: each part on it becomes the child of the part that was its child, the node it hung on and the node it hung by trade places (surface mounts too), the new root has no parent. Poses, ids, symmetry groups, stages and settings are untouched, so the craft does not move. The offset a part had from its node mate is carried across the reversed link (`NaturalAssemblyPose`) so Move's limit means the same. The entries are put in the order a saved file loads (root first, then breadth first), parked parts last. Refused (with the reason) for the root, an unknown part, a parked part and a fuel line or strut.
- `EditorAssemblyDraft.MoveWholeCraft(pose)`: the root goes to the pose and every connected part follows rigidly; nothing is re-created.
- `EditorHangarTool.ReRoot` is accepted by the draft.
- `EditorCraftFiles.SaveTo(path)` and `IsBookkeepingFile`; `RevertRule.EditorShipName(record)` / `EditorSavedPath(record)`.

**Godot head**
- `VesselEditor`: polls the draft every third frame; a change counts as finished once two looks see it with no mouse button down, no part in hand and no gizmo drag, then it is a history step (so a drag or a slider is one step and the half-way states of a pick-up are never recorded). Ctrl+Z / Ctrl+Y / Ctrl+Shift+Z (`_UnhandledInput`, only while the keys are enabled: not while typing); a part in hand goes back first, a change still waiting is recorded first. Undo rebuilds the scene, the flag and the markers, closes the part windows and clears the gizmo; the crew seats (by part index) are reset only when the list of parts changed. Load and revert start the history again; Clear is done in place and is itself a step. `ReRootOn(id)` for the tool's click; the tool stays active.
- `EditorPlacementController`: picking the root with the Place tool takes a `CraftGrip`: the draft is left as it is, the placed craft is hidden and drawn as the ghost (the root and its branch). The ghost root follows the pointer on the plane that faces the camera through the point of the craft that was taken (the grip offset keeps the root where it was, so nothing jumps; when the camera turns the plane is carried to the point as it is); `ClampWholeCraft` moves the ghost's whole box back inside `EditorScene.HallBounds()` (the room's bounds from `EditorInteriorPlan`) and above `GroundHeight`; a craft already out of the hall when taken keeps the room it had. The click that puts it down is `MoveWholeCraft(ghostPose)`; Escape just shows it again; a drop on the catalogue deletes the whole craft (Ctrl+Z brings it back). A non-root pick-up now keeps a captured state and a cancel restores it exactly (the old restore re-appended the entries and lost the symmetry methods and stage count the pick-up dissolved). In the Re-root tool a click raises `ReRootClicked`.
- `EditorScene`: `SetHoverOutline(indices, colour)` (a second outline set named `HoverOutline`, width 4 px, skipping the selected parts), `HallBounds()`, `GhostBounds()`; `EditorPartModels.Meshes` skips both outline names.
- `VesselEditor.RefreshHoverOutline`: about 20 times a second and only when the cursor, the drawn craft or the selection changed, with nothing in hand and the pointer over the 3D view (not a panel or window), the part under the cursor and its symmetry set are outlined, green on the root, blue elsewhere; Action Groups mode keeps its own highlight.
- `EditorToolStrip`: a fourth tool, "Re-root"; the gizmo treats it like Place (no handles).
- Revert: `VesselEditor.TypedShipName`/`SavedPath`; `Save` writes over `SavedPath` while the name is unchanged and the file is in the game's own Ships folder (the install's files are never written); `LoadFile(path, name, savedPath)`. `Boot.LaunchFromEditor` passes the name and file into `LaunchFromHub` and so into the revert record (`CraftName`, `CraftPath`); `RevertToEditorOf` loads `revert.craft` under `RevertRule.EditorShipName` over `RevertRule.EditorSavedPath`. Saves from before this plan (name "Launch Vehicle", path `launch.craft`) reopen unnamed, as before.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Craft/EditorAssemblyDraft.cs` | Modify | `partial`; Re-root tool accepted |
| `sim/Craft/EditorAssemblyDraft.State.cs`, `.ReRoot.cs`, `.MoveCraft.cs`, `EditorDraftHistory.cs` | New | Frozen state, history, re-root, whole-craft move |
| `sim/Craft/EditorCraftFiles.cs`, `sim/Presentation/RevertRule.cs`, `sim/Craft/EditorHangarTool.cs` | Modify | `SaveTo`, bookkeeping files, editor name and path of a record, enum doc |
| `godot/Scripts/Editor/VesselEditor.cs` | Modify | History, keys, Re-root, hover outline, saved path, in-place Clear |
| `godot/Scripts/Editor/EditorPlacementController.cs` | Modify | Whole-craft grip, clamp, Re-root click, exact pick-up cancel |
| `godot/Scripts/Editor/EditorScene.cs`, `EditorPartModels.cs`, `EditorGizmo.cs` | Modify | Hover outline, hall and ghost bounds, Re-root tool in the gizmo |
| `godot/Scripts/Ui/EditorToolStrip.cs` | Modify | Re-root button |
| `godot/Scripts/Hub/Boot.Hub.cs`, `Boot.Vessels.cs` | Modify | Editor name and file into the revert record; revert reopens under them |
| `godot/Scripts/Editor/EditorCheck.Tools.cs`, `EditorCheck.cs`, `Boot/BootFlow.cs`, `Hub/PauseCheck.cs` | New / Modify | Scenario `editor-tools`; revert checks in `pause` |
| `tests/Periapsis.Sim.Tests/EditorTools393Tests.cs`, `EditorAssemblyDraftTests.cs` | New / Modify | Unit tests |
| `godot/README.md` | Modify | The scenario and the keys |

## Verification

- `EditorTools393Tests` (16): the re-rooted tree by hand (links, nodes, order, occupancy, poses, groups, stages), there-and-back gives the original links, a surface-mounted root, save and load of a re-rooted craft (VAB and SPH frames, stack and surface roots), refusals leave the state untouched, the offset across a reversed link, the whole-craft move (rigid, ids and stages kept, parked part stays), an undo and redo walk over place, move, symmetry pair, action group, variant, stage, flag and remove, a new change dropping the redo side, 50 steps kept, a cancelled pick-up leaving no step, re-root as one step, a revert round trip (name, file, flag, stages, writing over the same file; one file in the folder), an unnamed launch reopening unnamed.
- Harness `editor-tools` (numbers in the task doc's report), `pause` (name, file, flag, 8 stages and every part's settings after a real launch and Revert to VAB; saving again leaves one file), and the regression scenarios `editor`, `editor-fixes`, `editor-gizmo`, `editor-staging`, `editor-actiongroups`.

## Open

- A part pick-up and re-place (not the whole craft) still makes new entries, so the stages and symmetry of the parts *below* a moved branch are lost; a single part keeps its own settings. Fixing it needs the commit to carry ids, stages and groups across (a plan of its own).
- Undo does not restore the crew seats (they are by part index and are reset when the part list changes) nor the tool settings.
- The craft is moved on the camera-facing plane; there is no separate keyboard nudge in depth.
- A fixed panel's saved deploy state (Kerbal X has two) is read from a stock file and never written back (the part cannot fold): a pre-existing round trip quirk, not changed here.
