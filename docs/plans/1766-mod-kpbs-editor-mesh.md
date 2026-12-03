# 1766: KPBS corridors in the editor: the scripted craft lands, the attach changes reach the native host, the other three parts checked

**Status:** done for the editor check (`-mods-kpbs-mesh`, strict; all checks pass). Builds on plan 1763 (`1763-mod-mesh-visibility.md`, whose Outcome 3 left the editor open). Branch `mod-kpbs-editor-mesh` from `origin/experimental-native-modssupport`.

## Goal

1. The harness's scripted craft actually lands in the editor (the status shows the parts), by the same path a player's placement takes.
2. The editor passes attach and detach changes to the native host, so the corridor's hidden objects follow its attachments. The check is strict again.
3. `KKAOSS_drill`, `KKAOSS_CrossSection_g` and `KKAOSS_corridor_4` (the open known-bugs entry) get the same look: their hidden sets recorded, and a picture.
4. Screenshots of the editor, and a profile of the editor frame with nothing changing.

## Outcome

1. **The scripted craft lands (harness).** Two causes, both fixed. (a) The run was missing `-mods ModuleManager,CommunityCategoryKit,CommunityResourcePack,PlanetaryBaseInc`: without it `KKAOSS_corridor_6` is not in the part catalogue and step 5 threw `KeyNotFoundException` (run 1, `harness-editor-part-mods.json`, `engineErrors`). (b) The script changed the draft and called `Scene.Rebuild` only. The status (`VesselEditor.UpdateStatus`) runs on `DraftChanged`, which only a placement raises, so the status read "0 parts" while the building drew the part. The first part is now placed with `EditorPlacementController.Pick` (a player's catalogue pick: `PlaceRoot`, then the placement refresh), and each later script edit is followed by the new `EditorPlacementController.DraftEdited()` (the same refresh as the private `Changed()`). Run 3 (`-mods` set, old check) showed "1 part" and the corridor in the picture.
2. **Editor attach and detach reach the native host: yes, after one generic fix.** The editor rebuilds the whole stand-in craft at each change (`SupplyEditorCraft`, every ≥ 0.5 s when the version moves), so the stack links reach the stand-ins through `LinkAttachment`. What was missing: the editor's stand-ins never ran their modules, because the engine's loop does not visit an editor part (the plan 1761 note in `UpdateModules`). `SupplyEditorCraft` now runs `UpdateModules` (each module's `Start` once, then `Update`) on every stand-in after all links are set. It runs once per craft change, never per frame. With the modules run, the corridor's module reads the attachments the craft has: the pod on its top hides Front, the tank on its front keeps it, and taking the tank off hides it again (run 5 and run 6, all checks pass). I did not run an A/B without `UpdateModules`; the claim is that the post-link update is needed for the pod state, which is linked after the corridor is created.
3. **The module's rule with nothing attached (measured in flight and in the editor).** `ModelObjectVisibilityTests.Corridor_alone_with_no_attachment_reports_what_the_module_decides` (new, install-backed, 27 s) flies the corridor with nothing on it: it reports nothing off, the same as the editor's alone state. The existing fixture puts a pod on the corridor's top, which is why it reports Front. So the brief's expectation "corridor alone hides Front" is not the module's rule: with no attachment at all the corridor keeps every object on (its default `showAllWithNoAttachment`; plan 1759 records it as true by default). The editor check asserts what the module does: alone reports nothing, the pod on top hides Front, the tank keeps it. The channel carries what the module decides; it does not decide itself.
4. **Strict `-mods-kpbs-mesh` (`EditorCheck.ModMesh.cs`).** Four states, each asserted with `Check`: alone (one part, nothing off); pod on top (two parts, Front off); pod plus tank on the front (three parts, Front not off); tank taken off (Front off again). Run 6 `passed: true`, `failures: []`.
5. **Other three parts (recorded, not asserted; the expected rule is not measured for them).** Each placed as the root (`Pick`), alone, then with a pod on its probed node:

   | Part | Node the pod goes on | Alone: hidden | With a pod: hidden |
   |---|---|---|---|
   | `KKAOSS_drill` | `node_stack_back` | `Base_Front` | `Base_Front` |
   | `KKAOSS_CrossSection_g` | `node_stack_top` | `Base_Bottom_Left,Base_Bottom_Right,Base_Top_Left,Base_Top_Right` | `Base_Top_Left,Base_Top_Right,Bottom,Front,Left,Right` |
   | `KKAOSS_corridor_4` | `node_stack_top` | nothing | `Bottom,Left,Right` |

   The drill and the cross-section hide objects with nothing attached (their config sets `showAllWithNoAttachment = false` on the drill; the cross-section also has `replaceNodeNames`). Whether these sets match the original game is not checked: `known-bugs.md` keeps that open. Every probe attached (the check asserts two parts in each draft).
6. **Screenshots (`C:\tmp\kpbs7-shots`, 9 PNGs, from run 6).** Taken with the VAB's own lighting: the harness does not set a time of day, so "sun high" was not arranged and the colour is the VAB's. Read individually:
   - `kpbs-mesh-corridor-alone.png`: status "1 part, 0.170 t dry"; the corridor as a closed box with its round end faces; nothing hidden.
   - `kpbs-mesh-corridor-pod.png`: "2 parts, 0.970 t dry"; the pod above the corridor; the corridor's lower part is behind the build bar, so the Front difference is not visible here (the report carries it).
   - `kpbs-mesh-corridor-tank.png`: "3 parts, 1.220 t dry"; the tank enters the corridor from the left side (its front).
   - `kpbs-mesh-drill-alone.png` / `-pod.png`: a grey box; with the pod, the pod hangs below it (1.700 t).
   - `kpbs-mesh-CrossSection_g-alone.png` / `-pod.png`: a square cube with four panels, a round opening on its left; the pod is above it, out of frame.
   - `kpbs-mesh-corridor_4-alone.png` / `-pod.png`: a four-way corridor with round ends; the pod above it, out of frame.
   The hidden objects are small in these frames; the reported names are the evidence, not the picture.
7. **Editor frame with nothing changing (profile).** `editor-perf -perf-craft kpbs-perf.craft` (pod, corridor with pod and tank, three parts; `PERIAPSIS_FRAME_PROF=1`, `PERIAPSIS_MODHOST_NATIVE=1`), idle phase, 240 frames. The run used `--max-fps 30`, so the wall time (33.4 ms mean) is the cap, not the cost. The scopes per frame: `ed.ambient` 0.44 ms, `ed.tool-strip` 0.12, `ed.symmetry-bar` 0.08, `ed.editor-process` 0.03; no per-part or mod-layer scope appears in the idle frame. The check that costs per frame is one integer compare (`EditorHiddenVersion` against the last applied value in `EditorScene._Process`). The per-craft-change cost (`UpdateModules`, the hidden-name sets) runs once per change. A cost measurement against a layer-off baseline was not made: the KPBS craft cannot load without the layer.
8. **Tests.** Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow" -o <worktree>/simout-quick`): Data 1313 passed, 0 failed; ModHost.Native 79 passed, 0 failed; Sim 6186 passed, 0 failed, 1 skipped (6187 total). Install-backed `ModelObjectVisibilityTests` with `PERIAPSIS_MOD_CORPUS` set to the KPBS install copy: 3 of 3 passed (the new alone case included).
9. **Warnings.** `dotnet build godot/Periapsis.Godot.csproj --no-incremental` after the last source change: 0 warnings, 0 errors. The solution run's 32 MSB3026 lines ("could not copy" the test host's `lib` files) are a file-lock on the shared NuGet test-host copy during that run, not compiler warnings. A `dotnet build Periapsis.sln --no-incremental` afterwards: 0 warnings, 0 errors, no MSB3026.

## Changes

- `godot/Scripts/Editor/EditorPlacementController.cs`: `DraftEdited()` (public; the placement refresh for a script edit).
- `godot/Scripts/Harness/Editor/EditorCheck.ModMesh.cs`: the four states with strict checks; the three probes; the root placed with `Pick`; `DraftEdited` after every script edit.
- `modhost/Runtime/NativeModuleProvider.cs`: `SupplyEditorCraft` runs `UpdateModules` on every stand-in after all links are set.
- `modhost/Tests/ModelObjectVisibilityTests.cs`: `Corridor_alone_with_no_attachment_reports_what_the_module_decides` (flight, nothing attached: reports nothing).
- `docs/plans/known-bugs.md`: the KPBS entry rewritten: the three parts are checked in the editor; the open part is the comparison with the shipped game.
- `docs/plans/1766-mod-kpbs-editor-mesh.md`: this plan.

## Not done

- The three probed parts' hidden sets against the shipped game (see known-bugs).
- A layer-off baseline for the editor frame cost; a frame profile without the 30 fps cap.
- "Sun high" for the screenshots: the VAB lighting was not changed; the pictures show the VAB's own light.
- An A/B run without `UpdateModules` (Outcome 2 states the need from the mechanism, not a measurement).
