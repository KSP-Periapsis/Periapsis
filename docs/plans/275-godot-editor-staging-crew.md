# 275-godot-editor-staging-crew.md — Editor staging column and crew assignment (Godot step 7, part B)

**Status:** DONE, uncommitted (2026-10-16). Staging and crew rules shared (`EditorStaging`, `EditorCrewAssignment`); Unity panels repointed; Godot staging column and crew window; harness pick rule fixed; stages identical across heads both ways. Not committed.

## Goal

The Godot editor gets the staging column (stages as cards with Δv and TWR, parts as chips, drag a part to another stage, drag a
stage to reorder, add/remove stages, the unstaged row, hover highlights the parts on the craft) and crew assignment (seat each
crew part from the game's roster). A craft staged and crewed in Godot saves a `.craft` that the Unity editor opens with the same
stages and crew, and the Godot editor's stage Δv equals the sim's. Also closes plan 274's loose ends. Replaces the backlog stub
`godot-editor-staging-crew`.

## Problem

- Unity: `VesselEditor/EditorStagingUI.cs` (874) with drag items/drop zones/visual, `EditorCrewUI.cs` (274).
- Shared already: `EditorAssemblyDraft` stage operations, `EditorStageAnalysis`, the craft writer/loader, `PartCrewCapacity`, `CrewRoster`.
- Rules still Unity-only: auto-staging of newly placed engines/decouplers/parachutes (`AutoStagePrimaryParts`,
  `FindOrCreateParachuteStage`, `FindDecouplerEnginePartner`, `IsOppositeRole`), which members a row shows and which are secondary
  (`FilterShowable`, `IsSecondary`), the row-rebuild signature, crew eligibility and seat cycling (`Eligible`, `Next`, the
  `(default)`/`(empty)` choices), loading the game roster for the editor (`LoadGameRoster`), publishing the manifest.
- Plan 274 left: Unity's in-hand rotation keys and `DiagnoseAttach` still hold their own copies; the `editor` harness hides the
  decouplers during the booster step (Godot picks the decoupler mesh where Unity's pick box is not yet built).

## Solution

- **Shared:** an `EditorStaging` helper in `sim/Craft` (auto-stage, partner finding, row membership and secondary flags, signature)
  and `EditorCrewAssignment` in `sim/Crew` (eligible members, seat cycle, manifest by part index, roster from save text via plan
  260's `LaunchCrew`). Unity's staging and crew UIs call them. Rotation steps and attach diagnosis in Unity call plan 274's
  `EditorPlacement` (delete their copies).
- **Godot:** `EditorStagingColumn` (kit cards like plan 267's stage stack; Godot drag and drop via `_GetDragData`/`_DropData`),
  hover highlight on the craft, `EditorCrewWindow`; the crew manifest goes with the launch as in Unity (`EditorLaunchHandoff`).
- **Harness fix:** the Godot editor picks the parent by the same rule as Unity (a part's pick volume is its collider/bounds as
  Unity's, or Unity's pick-box timing is matched) so the harness no longer hides parts; state which rule was chosen and why.

## Verification

- **Unit:** auto-staging a stack (engine, decoupler, chute) produces the stage layout Unity produces for the same placement order
  (hand-listed); seat cycle order; manifest mapping.
- **Godot harness `editor-staging`:** build the plan-274 craft, move one booster decoupler to another stage, reorder two stages, add
  an empty stage and remove it, seat two named crew in the pod; save. Stage Δv per card equals `EditorStageAnalysis` and the
  flight stage stack after launch (same numbers). Screenshots viewed.
- **Cross-head:** Unity editor opens the file (MCP, temp roots) with identical stages and crew (dump both); Unity-staged file opens
  in Godot identically. The `editor` harness passes without hiding parts.
- **Regression:** `dotnet test`; Unity offline compile; Unity scripted build `.craft` unchanged vs plan 274's baseline; Godot `editor`, `hub`, `launch`.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Auto-staging order differs subtly | Medium | Compare Unity's stage dump of the scripted build before/after |
| Drag-and-drop in synthetic input | Medium | Drive Godot's drag API directly in the harness where events are unreliable; say so |
| Real roster/saves | High | Temp roots only (AGENTS.md) |

## Outcome

- **Shared rules** (new, with tests): `sim/Craft/EditorStaging` (auto-staging of engines, decouplers and clamps, parachutes, fairings; the decoupler-engine partner; which members a row shows and which are secondary; the drops; the change signature; the analysis with the home-body constants; titles and the column order) and `sim/Crew/EditorCrewAssignment` (the seat cycle, who is eligible, the manifest by part index, the roster read from the save text, a text form of the manifest). Unity repointed: `EditorStagingUI` 874 -> 595 lines (the auto-stager, partner search, filter, secondary test and signature are gone), `EditorStagingDropZone` (calls `DropPart` and `DropStage`), `EditorCrewUI` (the roster parse, the cycle and the manifest are the shared class's), `PlacementController` (the rotation keys take the angle, axis and sign from `EditorPlacement.StepDegrees`, `StepAxis` and `StepIsNegative`; `DiagnoseAttach` is `EditorPlacement.Diagnose` and its three wrapper helpers are deleted). `DiagnoseAttach` no longer prints the world position (the shared report gives the position in the parent's frame).
- **Tests:** Data 957 (unchanged), Sim 2625 -> 2638 (+13, `EditorStagingTests`); `dotnet test Periapsis.sln` printed both `Passed!` lines. Hand values: pod, decoupler, tank and engine stacked in that order stage as `1:engine 0:decoupler` and, with a chute added, `2:engine 1:decoupler 0:chute`; an engine under a decoupler shares its stage, and two chutes share the bottom one; a draft that arrives with its parts is not staged; a part dragged back to unstaged stays there; tanks are not shown, a panel is shown dimmed, an unknown part is kept; the column is the draft's rows reversed (raw 0 on top, the stage that fires first at the bottom); a seat cycles default, Ada, Bo, Di (Cy, lost, is not offered), empty, default; a person seated elsewhere is skipped; the manifest is null until a seat is chosen and leaves default and empty seats out; the roster comes from the save's `ROSTER` (also inside `GAME`) else the default.
- **Unity before and after.** Scripted build (`EditorScriptedBuild`): before and after saved **identical files** (`craftdiff.py`: 12 parts, largest difference 0). Its stage dump is empty both times (the build runs in one frame, and a draft the panel first sees with its parts counts as staged by its file), so `EditorStageProbeBegin` and `EditorStageProbeFill` add the same parts in a later frame: before and after **identical**, stage 0 liquidEngine, stage 1 three radialDecoupler, the rest unstaged, stage 0 3148.0 m/s TWR 3.156, stage 1 0, footer "Total dV 3148 m/s". The new harness methods ran after the refactor (a stale assembly would have said not found); offline compile (C# 9) 0 errors, 0 warnings; plugins synced.
- **Godot** (`editor-staging`, 1600x900, about 18 s): the plan-274 build placed through input with the column watching is auto-staged exactly as Unity stages it (stage 0 the engine at **3148.0 m/s, TWR 3.156**, stage 1 the three decouplers, the panel an unstaged dimmed chip; the card reads "dV 3148"). A crew cabin goes on the pod (the pod has one seat). Through the column's own controls: "+ Stage" adds a card; a decoupler chip dragged to it moves all three decouplers (the symmetry set); a stage header dragged to the engine's card reorders (decouplers 0, engine 1); "-" removes the empty top stage; "+ Stage" then "-" leaves the stages as they were; the panel chip is dragged into a stage (it stays a dimmed chip) and back to unstaged. All four drags are **pushed mouse events** (press, motion past the drag threshold, motion, release); the fallback to the column's `Drop` was not needed. Hover: a chip lights its one part, a header lights the stage's parts and the passive parts up the stack (5 parts), the pointer leaving clears it. Crew window: the Crew button opens it, one press per seat seats Tamon Glenton in the pod and Galon Rainby and Selis Mosswell in the cabin (the second cabin seat skips the person already seated), status "Crew: as chosen". Saved as `Plan275 Staged.craft`: it loads back with the same stage for every part. Launch: the craft stands on the pad, and the flight's stage stack reads **2540.5 m/s for the engine stage (stage 1) and 0 for the decoupler stage (stage 0), the same as the editor's analysis and card (total 2540.4578 against 2540.4578)**; the three people chosen are aboard, in the pod and the cabin.
- **Cross-head** (Unity through MCP with a temp saves root): the Godot-staged file opened in the Unity editor with **identical** stages (stage 0 three decouplers, stage 1 the engine, the rest unstaged; analysis S1 2540.5 m/s TWR 2.771, S0 0 and 0), and the same three seat choices give the **identical manifest text** (`crew mk1pod_v2: Tamon Glenton`, `crew MK1CrewCabin: Galon Rainby, Selis Mosswell`). The reverse: the Unity editor opened that file, dropped the panel into a new stage with the shared `DropPart`, and saved; the Godot editor opened it with **identical** stages (3 stages, the panel in stage 2, analysis S2 0, S1 2540.5, S0 0). The crew is not in the `.craft` (it never was: it travels with the launch), so "same crew" is the manifest the same seat choices make; a Unity launch with a manifest was not run.
- **Harness pick rule** (`editor` no longer hides parts): for a surface mount, Unity's rule is that a part with no mesh collider (the radial decoupler is a pick box there) is hit only when no part with a mesh collider is behind it, so the booster lies on the tank behind a decoupler the cursor is on. The Godot editor now takes a mount's hit from the parts whose model has a collision mesh (`EditorPartModels.HasMeshCollider`: any `IsCollision` mesh in the object tree; radial decoupler false, fuel tank true; a part whose model did not read counts as true, as in Unity) and falls back to every drawn part only when none is hit; picking a part off the craft still takes the nearest drawn hit. `editor` passes with no `Hide` call: largest difference to the Unity baseline **1.9187e-05** (the same as before), 12 parts, 7827.5 kg on the pad, loads back equal. The fallback to drawn triangles stands in for Unity's box, which is not built here.
- **Baselines** (before and after): Godot `launch` (Kerbal X) altitude 3895.4942 m, vertical 264.8431 m/s, UT 11730.7031, 70 parts, **identical**; `hub` passed both times (runway heading 90.0974 before, 90.0753 after, limit 1; persistent save 46740 -> 46818 bytes, because a hub launch now seats the craft from the game's roster as the Unity host does, so the saved roster carries the assigned crew); `editor` as above. Godot build: 24 warnings before and after, none in `godot/`.
- **Screenshots** (viewed): `scratchpad/s5/out/` (`s3` for the first look): `editor-staging-built.png` (first look in `s3`: the column overflowed its panel's right edge when a card's title and readout were long; fixed with a wider column and clipped labels, and seen fixed in `-moved.png`), `-hover-stage.png` (pod, tank and decouplers tinted), `-crew.png`, `-moved.png`, `-reordered.png`, `-unity-file.png`, `-launched.png` (the flight's stack: Stage 1 2540 m/s, Stage 0 0 m/s). `-added.png`, `-hover-chip.png` and `-saved.png` are written but were not looked at.
- **Real saves and settings protected:** Unity: `PeriapsisHarness.UseSavesRoot(<scratchpad>/unity-saves)` before every play-mode call; `UseGame()` was called once, with that root set (the first baseline), and made the temp root's own `sandbox`; no game of the owner's was named or opened. Godot: every run passed `-saves`, `-content-settings` and `-out` in temp folders (the scenarios refuse to run without them). Nothing under `%LOCALAPPDATA%\Periapsis` is newer than the start of the session.
- **Not run / not done:** the Unity staging panel and crew window were not looked at (rows were read through `DescribeReadout` and the dumps; a drag in the Unity UI itself was not performed, the drop is the shared `DropPart` called through the harness); the Unity rotation keys after the refactor (no key press test; the math is the old one with the angle, axis and sign read from the shared helpers); the Unity `DiagnoseAttach` output after the refactor was not read; a Unity launch with a manifest; staging and crew in the spaceplane hangar in either head; the other Godot flight scenarios (`staging`, `quicksave`, `ascent`, ...); Linux and macOS. Left on purpose: the offset gizmo, the part windows and the building interiors (plan 276); a Godot editor autosave of the draft; the crew choices reset when the editor is entered again or a craft is loaded (Unity resets them on its scene load).
