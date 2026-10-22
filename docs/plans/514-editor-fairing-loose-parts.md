# Plan 514: editor fairing build, loose parts, variant extents, timed note

Task doc: `514-editor-fairing-loose-parts-task.md`. Owner reports of 2026-10-22 (vessel editor).

## Problems and decisions

1. **A right click cancelled the fairing build.** Owner decision: a right click steps back one section (`EditorFairingBuild.RemoveLast`), the build stays open; Escape or leaving the build mode ends it.
2. **A section at the narrowest radius** (pulled in to the axis, `capRadius`) closes the fairing to a point and ends the build, as the original does: `FairingBuild.IsClosing` (data), used by `EditorFairingBuild.AddSection`.
3. **Poodle-class engine cannot be left loose.** The loose-drop path (`EditorPlacement.Commit` with no candidate, `PlaceFree`) has no attach requirement, and a corpus test now drops every part of the install loose beside a root and checks it is added, not connected to the root and left out of `CopyConnectedToRoot` (all pass). The part has stack attach rules only (`attachRules = 1,0,1,0,0`), which is not the cause. What was found instead: its extent box was one box over every object of the model (both bell variants), see 4. The loose-drop refusal itself was not reproduced at sim level; it stays open if the owner still sees it (needs the exact steps).
4. **A part variant's colliders/extents.** The box the ground, the inertia and the collision spheres use (`PartMeshBounds`) ignored `GAMEOBJECTS`, so the double-bell Poodle took the single-bell one's extended bell. `PartMeshBounds.Build` now counts only the objects the variant shows: the default variant's box under the plain key, every other object-toggling variant's under `PartExtentKey.Of(key, variant)`; `CraftAssemblyPart.Variant` carries the saved variant and every extent lookup uses `PartExtentKey.TryGet`.
5. **A refused launch note stayed on screen for good.** The editor's note is now timed (6 s, `VesselEditor.NoteSeconds`).
6. **Shift+X** steps the symmetry count down (radial and mirror modes): `EditorAssemblyDraft.CycleCount(reverse)`, called with the Shift state from `VesselEditor`; test `Shift_X_steps_the_symmetry_count_down`.

## Outcome

- Tests (`EditorLoose514Tests`): closing rule; all parts droppable loose (corpus); 52 parts with object-toggling variants each get a box per variant (listed with their extent heights in the test output), the Poodle's two bell variants have different boxes.
- Harness `-harness editor-fairing` passes: right click leaves 3 sections and the build open, Escape ends it keeping the shell, a section at radius 0 closes and ends the build (two-section shell).
- Not run: the full test suite, flight-side checks of the variant boxes, the loose-drop in the live editor.
