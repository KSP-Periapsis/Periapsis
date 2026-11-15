# 1717 - Alt-pick of any part moves the whole craft

GitHub issue KSP-Periapsis/Periapsis#11. Owner request (2026-11-15, approved in the request itself): in the editor (VAB and SPH), holding Alt while picking up any part, not only the root, moves the whole craft, the same as picking up the root, with the same snapping, symmetry and placement rules.

## Design choice (owner, recorded here)

The original game uses Shift for this. In Periapsis Shift is already the copy (a Shift pick takes a copy of the branch and the original stays), so the whole-craft pick uses Alt.

## Evidence

- Before this plan a pick of the root with the Place tool took the whole craft (`EditorPlacementController.PickOff`, `pickingRoot` branch: the craft is hidden, drawn as a ghost, held where the player took hold of it, put down by `EditorAssemblyDraft.MoveWholeCraft`). A pick of any other connected part took that part's branch off the craft (`DetachBranchBreakingSymmetry`).
- Alt already had two uses in the editor, and neither is a pick:
  - while a part is in hand, Alt held turns surface snap off for that placement (`EditorSurfaceAttach.Resolve(..., draft.SurfaceSnap && !Input.IsKeyPressed(Key.Alt), ...)`);
  - while a fairing is built, Alt is the fine step (`EditorFairingBuild`).
  Neither runs during a click that picks up a part (the whole-craft grip path does not read surface candidates, `Hover` skips them when `wasRoot`), so Alt keeps both uses. Nothing was moved to another key.
- The editor has no key list: the tool strip has labels and tooltips for the buttons, the placement keys are not written out in the UI, and the seven string files carry no pick or Shift/Alt help. So no help text was changed and no string was added in seven languages.
- The Move and Rotate tools select a connected part for the offset gizmo (a pick of the root does the same). The rule keeps that: Alt with those tools does not pick anything up.

## What changed

- `sim/Craft/EditorPickRule.cs` (new): `EditorClickPick` (Select, Copy, Branch, WholeCraft) and `EditorPickRule.ClickPick(placeTool, hasGizmo, connectedToRoot, isRoot, shift, alt)`, the one rule of a click on a placed part with an empty hand.
  - Shift with the Place tool: Copy (unchanged, Alt does not change it).
  - Place tool, or no gizmo, or a parked part: WholeCraft when the part is connected to the root and is the root or Alt is held; otherwise Branch (a parked part is picked as its loose assembly, unchanged).
  - Move or Rotate tool with a gizmo: Select (unchanged).
- `godot/Scripts/Editor/EditorPlacementController.cs`:
  - `IdleClick(shift, alt)` reads the rule; `_Input` passes `press.AltPressed`.
  - `PickOff(duplicate, wholeCraft = false)`: with `wholeCraft`, not duplicate, and the part connected to the root, the entry becomes the root, so the existing root path runs (its part, its whole tree as the held branch, its pose, the grip). The grip keeps the point that was clicked (`HeldPoint = hit.Point`), so the craft stays under the pointer where it was taken.
  - Put down, cancel and discard are the root's own (`MoveWholeCraft`, `Escape` restores the draft, a drop on the catalogue deletes the craft as before).
- Nothing in `sim/` changes behaviour; `EditorPickRule` is the new pure rule.

## Tests

- `tests/Periapsis.Sim.Tests/EditorPickRuleTests.cs` (9 facts, the whole table): root and attached parts with and without Alt, parked parts with Alt, Shift copy with and without Alt, Move and Rotate tools with and without Alt and without a gizmo.
- Harness `editor-tools`, new step `AddToolsAltPick` (`godot/Scripts/Harness/Editor/EditorCheck.Tools.cs`): a pod, a fuel tank and a second tank under it. The lower tank is clicked with no Alt: a branch of one comes into the hand (ghost of 1), Escape restores the draft exactly. Then Alt-clicked (the press and release carry `AltPressed`): the whole craft is in the hand (ghost of 3, the draft unchanged, the held root where it was taken). Dragged by 150 and -70 px: the grip point stays under the pointer (within 2 px), the root moves. Put down: 3 parts, every part keeps its id, parent, nodes, symmetry group and stage, every part moved by the same offset as the root (within 1e-6 m), every part keeps its place relative to the root, every part is connected and drawn.
- Quick tier: `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, two `Passed!` lines: Data 1346 passed; Sim 6163 passed, 1 skipped; 0 warnings from the build.

## Verification

- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.
- `-harness editor-tools` (1 check step added): passed, `harness-editor-tools.json` `altPick` moved 1.517 m, grip error 6e-14 px, `altPickPutDown` 3 parts.
- `-harness editor-gizmo` at `--resolution 1600x900` (the Move tool and gizmo path, which the change touches): passed.

## Not verified

- The control that a pre-fix build fails the new harness step was not run (reasoned: before the change an Alt-click takes the branch, so the "whole craft in hand" check fails).
- The other editor scenarios (`editor`, `editor-attach`, `editor-symmetry`) were not re-run; the Place-tool plain click path is covered by the new step's control and by the unit rule.
- Real mouse on a Windows keyboard with Alt (the Windows menu or Alt-tab focus behaviour) was not tried in a live window; the harness pushes the modifier on the event as a keyboard does.
- The RID and PagedAllocator messages at exit in the harness logs are the usual teardown noise; exit code was 0.
