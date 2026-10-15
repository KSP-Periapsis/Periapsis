# 274-godot-editor-core.md — Vessel editor core: shared placement rules and a Godot editor (Godot step 7, part A)

**Status:** DONE (2026-10-16). Placement, surface attach, symmetry copies and catalogue rules shared; Godot VAB/SPH editor builds, saves, loads and launches; .craft identical across heads (1.9e-5). Left for 275: Unity rotation keys and DiagnoseAttach still own copies; the editor harness hides decouplers during the booster step.

## Goal

Build a craft in the Godot head: open the VAB or SPH from the hub, pick parts from a catalogue, attach them by stack nodes
or to a surface, use radial/mirror symmetry, rotate, pick parts off and re-attach them, save to `.craft`, load, and launch.
The placement rules (which node mates with which, the ghost pose, surface-attach snapping, symmetry copies, subtree moves) live
once in `sim/Craft`, so a craft built in Godot saves byte-compatible with what the Unity editor writes, and opens identically
in it. Later parts of step 7: staging editor and crew (275), offset gizmo, part windows and interiors (276).

## Problem

- `unity/.../VesselEditor/PlacementController.cs` (2853 lines) holds most editor rules next to Unity calls: node mating
  (`TryGetMatingNode`, attach-rule checks `DiagnoseAttach`/`RulesText`, occupancy `FindOccupant`), the ghost pose
  (`ComputeGhostPose`, `AlignNodeToWorldDir`), surface attach (`EvaluateSurfaceCandidate`, `SquareNormalToAxis`,
  `SnapSurfaceHitToOctant`, `TryGetSurfaceNode`), rotation steps (`HandleInHandRotation`), pick-off/duplicate of subtrees
  (`TryPickOffPart`, `TryDuplicatePart`, `CommitSubtreeOnto`), and symmetry (`CollectSymmetryCopies`, `CollectSiblingTreeCopies`,
  `CollectUnityOrbitCopies`/`OrbitUnity` — orbit copies computed with Unity transforms, `TrySymmetryAttachLegal`).
- Already shared: `EditorAssemblyDraft` (+ craft loader/writer), `EditorSymmetry`, `EditorStageAnalysis`, `AttachCompatibility`,
  `AttachmentNode`, `PartCatalogue`.
- `PartCatalogueUI.cs` (1015) mixes category/filter/sort rules with UI.
- The Godot head has no editor.

## Solution

- **`sim/Craft/EditorPlacement`.** Engine-free placement in the assembly frame (`docs/23`): given the draft, the in-hand part
  (or subtree), a candidate parent and node, return legality (with the reason text) and the ghost pose; surface attach from a
  hit point and normal in the parent's model space (normal squaring and octant snap); rotation steps; commit, pick-off and
  duplicate as draft operations; symmetry copies (radial N and mirror) computed in the assembly frame, replacing the Unity
  transform orbit. Hit testing (ray vs meshes) stays per head and feeds the rule a parent-local hit.
- **Catalogue rules** (categories, filter, sort, search) → `data/Parts` beside `PartCatalogue`.
- **Unity** `PlacementController` and `PartCatalogueUI` call the shared code; behaviour unchanged, verified by building the same
  craft by script before and after and diffing the saved `.craft`.
- **Godot editor scene:** entered from the hub's VAB/SPH; editor camera (orbit, pan, zoom, height); the building interior is
  out of scope (plain floor) until 276; catalogue panel (kit), in-hand ghost following the cursor with node snap and surface
  attach, symmetry toolbar (radial count, mirror), rotate keys, pick-off/duplicate, save/load (`EditorAssemblyDraftCraftWriter`
  / loader, into the active game's Ships folder — temp roots in tests), launch to the pad or runway via the existing flow.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Craft/EditorPlacement.cs` (+ `EditorSurfaceAttach.cs`, `EditorSymmetryCopies.cs` as needed) | New | Shared placement |
| `data/Parts/PartCatalogueQuery.cs` | New | Catalogue rules |
| `unity/.../VesselEditor/PlacementController.cs`, `PartCatalogueUI.cs` | Modify | Call shared code |
| `unity/.../PeriapsisHarness.cs` | Modify | Scripted build for the before/after diff |
| `godot/Scripts/Editor/*` (scene, camera, catalogue, placement view, symmetry bar, save/load) | New | Godot editor |
| `godot/Scripts/Hub/*`, `Harness.cs` | Modify | Entry; scenarios |
| `tests/…` | New | Placement, symmetry, catalogue |

## Implementation Order

1. Unity baseline: scripted build of a test craft (stack + radial symmetry 3 + mirror pair + surface part) → `.craft` saved to temp.
2. `EditorPlacement` + tests; Unity repointed; same script → byte-identical `.craft` (or every difference explained).
3. Catalogue rules + tests; Unity repointed.
4. Godot editor scene, camera, catalogue, placement, symmetry, save/load, launch.
5. Cross-head `.craft` checks; docs; roadmap step 7 progress.

## Verification

- **Unit:** a stack node mate gives the child pose with the nodes coincident and opposed (hand numbers from two stock parts);
  an illegal mate (node size or attach rules) reports the reason; radial 3 copies are 120° apart about the parent axis; mirror
  copy is the reflection across the parent's plane; surface snap on a cylinder snaps the normal to the octant by hand.
- **Godot harness `editor`:** the same scripted build as Unity's baseline via synthetic clicks (catalogue, ghost, click to attach,
  symmetry keys) → save → the `.craft` equals Unity's baseline file (after the writer's normalisation: same parts, nodes,
  positions within 1e-4 m, rotations within 1e-4); load it back → the draft equals; launch → vessel on the pad with the same
  part count and mass as Unity's launch of that file.
- **Cross-head (step 7 "done when", first half):** the Godot-saved `.craft` opens in the Unity editor (MCP, temp roots) with the
  same entries; a Unity-saved `.craft` opens in Godot identically.
- **Regression:** `dotnet test`; Unity offline compile; Unity editor smoke (MCP: the scripted build, temp roots); Godot flight
  and hub scenarios unchanged.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Moving 2.8k lines of placement changes Unity's editor feel | High | Byte-level `.craft` diff of a scripted build before/after |
| Symmetry orbit in Unity transform space vs assembly frame | High | Hand-value unit tests; compare copy poses before/after |
| Scope (XL step) | High | Staging/crew (275) and gizmo/windows/interiors (276) out of this plan |

## Future Enhancements

1. Plan 275: staging editor and crew assignment.
2. Plan 276: offset/rotate gizmo, editor part windows, building interiors.

## Outcome

- **Shared rules** (new, with tests): `sim/Craft/EditorPlacement` (mating node, legality with a reason text, nearest legal stack node within 0.5 m, stack ghost pose, rotation steps, the commit of the held part with its picked-up branch and symmetry copies, the attach diagnosis), `EditorSurfaceAttach` (mount legality, the hit's refinement: drawn-mesh point and normal, 8-meridian snap, squaring to the axis, the surface ghost pose), `EditorSymmetryCopies` (siblings of a symmetric parent, the ring or twin about a single parent, the commit poses from stored poses), `EditorCraftFiles` (file name, save, launch file, load) and `data/Parts/PartCatalogueQuery` (category order and aliases, search, sort). Unity repointed: `PlacementController` (2853 -> 1994 lines: candidate search, ghost pose, surface hit, commit, subtree, symmetry copies; the transform-space orbit is gone), `PartCatalogueUI` (grouping, order, sort). Not repointed: Unity's rotation keys (they turn the Unity world's axes, a few lines), `DiagnoseAttach` (keeps its world-position output; its helpers delegate), the save/load UI's own file code. The catalogue sort is now ordinal and case-insensitive (the Unity list used the culture's order), ties broken by part name.
- **Tests:** Data 952 -> 957 (+5, `PartCatalogueQueryTests`), Sim 2596 -> 2625 (+21 `EditorPlacementTests`, +8 `EditorCraftFilesTests`); `dotnet test Periapsis.sln` printed both `Passed!` lines (957, 2625). Hand values: a stack mate puts a 2 m tank at (0, -1.5, 0) below a pod whose node is at -0.5 with the nodes coincident and opposed, and follows a parent turned a quarter; a node size of 3 against 1 and a rule string `01010` are refused with their reasons; radial 3 puts the copies at (-0.5, h, 0.866) and (-0.5, h, -0.866); the mirror pair flips X only; a hull hit at 20 degrees snaps to the 0 meridian and 30 degrees to 45; an 8 degree facet tilt is squared and a 40 degree flat face is not; W is a quarter about X, Shift a half; a three-copy surface commit lands three grouped copies; a picked-up branch keeps each descendant's pose relative to its parent.
- **Unity before and after** (the scripted build, `PeriapsisHarness.EditorScriptedBuild`, run through the placement controller's own pipeline via a seam: `HarnessBeginPlace/Hover/Commit` and a scripted cursor, no behaviour change while the cursor is null): a pod, a tank and an engine stacked, three radial decouplers and three fuelTankSmall boosters on the tank (Mirror x3), a basicFin mirror pair (Radial x2), one panel on the pod; 12 parts, groups g0-g2. Saved before the refactor and after it: **identical** apart from the part ids and `persistentId`, which are random per run (parts compared in file order with ids renumbered by index, `scratchpad/craftdiff.py`); largest position or rotation difference **1.4e-7**, against 4.3e-5 between two runs of the unchanged code (camera and float ray noise). Real Unity compile after the refactor: the new harness method ran (a stale assembly would have said not found). Files: `scratchpad/baseline/unity-before.craft`, `unity-before-2.craft` (a second run of the old code), `unity-after.craft`.
- **Godot editor** (scenario `editor`, 1600x900, about 11 s): the same build by synthetic input (the camera 7 m from each aim point along the Unity script's direction, a pushed cursor move and left click, X and R as key events, symmetry-bar buttons) saves `Plan274 Baseline.craft`; against the Unity baseline it matches entry by entry (parts, parents, node keys, 3 symmetry groups), **largest pose difference 1.9e-5** (limit 1e-4). It loads back to an equal draft (0 difference). One test accommodation: the three decouplers are hidden for the booster step, because the Unity script's rays land on the tank (the decouplers' pick boxes do not exist yet in the frame the script runs in) while the Godot ray hits the decoupler's drawn mesh. A picked-off engine goes back with every pose on Escape (the draft returns to 12 parts, 0 pose difference), Shift+click leaves the original, a drop on the catalogue deletes it (11 parts), W turns the held engine so its Y axis lies on Z. The catalogue lists the same parts per category as Unity's grids (16 categories, 483 cells: Aero 69, FuelTank 71, Engine 42, Coupling 30, Pods 28, Electrical 19, ...). The hangar (rotated root): the pod-and-tank stack stores (0, -1.3868, 0), the same as the assembly building's.
- **Cross-head:** the Godot-saved file opened in the Unity editor (MCP, temp saves root): 12 entries, saved again by Unity it equals the Godot file (difference 0, parts sorted by name and pose, since the loader's order differs from the build order). The Unity-saved baseline opened in the Godot editor: an equal draft (12 parts, 2.7875 t dry). Launch: Godot launched the saved file at the pad (12 parts, 7827.5 kg, landed); Unity launched both files (12 parts, mass 7828 kg for both; the Unity launch of the Godot file read the same numbers as the baseline's, so it may be the previous session still showing: the check does not tell them apart).
- **Baselines** (before and after): Godot `launch` altitude 3895.4942 m, vertical 264.8431 m/s, UT 11730.7031, 70 parts (identical); `hub` passed both times (pad and runway pickers list the same craft, persistent save 46740 bytes, runway heading 90.0998 before and 90.0753 after, limit 1). Godot build: 24 warnings before and after, all in sim/data, none in `godot/`. Unity offline compile (C# 9): 0 errors, 0 warnings; plugins synced (`unity/sync-plugins.ps1`).
- **Screenshots** (viewed): `scratchpad/ge10/out/` `editor-pickoff.png` (the picked-off engine's ghost snapped under the tank, attach marker, status line), `ge6/out/` `editor-built.png`, `editor-symmetry-ghost.png`, `editor-sph-stack.png`, `editor-launched.png`, `editor-unity-craft.png`, `editor-empty.png` is written but was not looked at. A first look found two defects, both fixed: the floor rose above a part picked off the craft (the engine ghost was under it), and the Launch button text was cut.
- **Real saves and settings protected:** Unity: `PeriapsisHarness.UseSavesRoot(<scratchpad>/unity-saves)` before every play-mode call; `UseGame()` was called once, with that root set, and created the temp root's own `sandbox` game (no game of the owner's was named or opened). Godot: every run passed `-saves`, `-content-settings` and `-out` (the game settings file) in temp folders; the `editor`, `hub` and `boot` scenarios refuse to run without them. The editor writes only into the active game's `Ships/<building>` and `Editor` folders, which in the harness are the temp game's.
- **Not run / not done:** Unity before and after for pick-off, Shift+copy, a part on one of a symmetric set (the sibling copy) and the spaceplane hangar (only the unit tests cover the moved sibling and branch code); the Unity catalogue panel was only counted (cells per category), not looked at; Unity part-in-hand visuals after the refactor; the other Godot flight scenarios (`staging`, `quicksave`, `ascent`, ...); Godot hangar build with surface mounts (stack only); Windows only. Left on purpose: the offset gizmo, the part windows and the building interiors (plan 276), staging and crew (plan 275), a Godot editor autosave of the draft between sessions (Unity has one). The floor is plain and follows the lowest part.
