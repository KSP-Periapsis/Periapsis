# 490-editor-attach-parts.md — Editor attaches mismatched and flipped parts, the heat shield is not staged, engines reach the ground, radial previews face out

**Status:** DONE (2026-10-22). Godot head and shared sim/data (Unity frozen).
**Branch:** `490-editor-attach-parts`
**Fixes:** five known-bugs entries of owner 2026-10-22, all deleted from the list: "Editor refuses stack nodes of very different sizes (10 m heat shield on a capsule)"; "Editor: a part flipped upside down won't attach to a stack node (NERV on a tank's top)"; "The 10 m inflatable heat shield is not deployable; staging it decouples it"; "NERV's collision shape is too short: the engine bell sinks into the ground" (with its audit of all engines); "Part previews of the radial parachutes (Mk2-R, Mk12-R) show their back side". Owner pre-approved; no separate approval stop. Builds on plan 485's node logic.

## Problem and cause

1. **Size gate.** `AttachmentCompatibility.Evaluate` refused two nodes more than one size class apart, a rule its own doc called a guess. The original lets any sizes attach.
2. **Flipped part.** `EditorPlacement.TryGetMatingNode` chose the held part's node by the node directions in the part's own frame, ignoring the turn the player had given it. An engine held upside down over a tank's top node was matched by its bottom node (now pointing up, 1.4 m from the tank's node), so the snap test never found it in range, and the snap pose would have turned the engine back upright.
3. **Heat shield.** The install's `InflatableHeatShield` (and `HeatShield0` to `HeatShield3`) carry `ModuleDecouple` with `stagingEnabled = False` ("HS Jettison Not Staged"); `PartStagingEligibility` ignored the key, so every shield was auto-staged as a decoupler and paired with an engine. The inflation itself (`ModuleAnimateGeneric`, one-shot, drag cube `A` 220 m2, saved `animTime`) was already modelled by plan 193 and has its own button.
4. **Ground box.** The vessel's ground contact and inertia rest on the part's drag-cube box (`BoxClearanceBelowCentre`, `SupportPoints`). `PartDatabase.cfg` has no cube for the NERV (`procedural = True`; also the engine plates and service modules), so it counted as a point at its origin, 1.78 m above the bell. The audit of all 39 engines against their mesh found three more: the cubes of the second-model Reliant (`liquidEngine_v2`), Swivel (`liquidEngine2_v2`) and Poodle (`liquidEngine2-2_v2`) are the first models' (the table is a known stale cache), 0.88, 0.84 and 1.18 m short of the drawn bottom.
5. **Radial previews.** The catalogue picture looked at every part from one fixed direction, so a radial parachute's hull side faced the camera.

## Solution

- `AttachmentCompatibility.Evaluate` has only the node-kind gate; `AttachmentConfidence.Guessed` and the size text are gone. A size may still steer which node snaps (the nearest pair wins; no size rule was added).
- `TryGetMatingNode` and `EvaluateStackMate` take the held part's rotation and the parent's (null: identity); `FindStackCandidate` passes the ghost's rotation and the parent's pose. The node markers use the same rotations. The snap pose was already built from the chosen node.
- `PartStagingEligibility`: a module with `stagingEnabled = False` does not make a part a stage action (`HasStageAction`) or a staged decoupler (`IsStagedDecouplerOrClamp`, used by the auto-stager's pairing); the part stays a decoupler for its part menu and is offered dimmed (`IsActionGroupCandidate`) so the player can still stage "HS Jettison". The five shields are the only decoupler parts it changes (5 of 19).
- `PartMeshBounds` (data): the box round a part's render meshes, in the part frame, from the install's model. It agrees with the stored cube of every part it was compared with (bottom and height to 1 cm). `PartModelData.MeshBoxes` holds it for every engine and every part with no cube (about fifty models, read in the bootstrap's part-model task from the shared extraction cache); `DemoFreePlaySession.Create` merges it into the extent table (`PartMeshBounds.MergeInto`): a part with no box takes its mesh box, and so does one whose stored cube stands more than 0.1 m above the mesh bottom. The drag cubes themselves are unchanged.
- `PartPreviewRules.OutwardDirection` (sim) says which side of a surface-mounted part faces away from the hull (the surface rule's own test: mesh along or against `node_attach`); plates, struts and parts with no surface node are left as they were. `PartPreviewRenderer.TurnedToFaceCamera` turns the stage pose about the vertical so that side faces the camera.

## File changes

| File | Change |
|---|---|
| `data/Parts/AttachCompatibility.cs` | Size gate removed |
| `sim/Craft/EditorPlacement.cs` | Rotation-aware mating node; one reason text |
| `godot/Scripts/Editor/EditorPlacementController.cs`, `EditorCheck.Nodes.cs` | Markers use the rotations |
| `sim/Presentation/PartCatalogue/PartStagingEligibility.cs`, `sim/Craft/EditorStaging.cs` | `stagingEnabled = False` |
| `data/Parts/PartMeshBounds.cs` (new), `sim/Presentation/PartModelData.cs`, `BootstrapData.cs`, `DemoFreePlaySession.cs` | Mesh boxes for ground and inertia |
| `sim/Presentation/PartCatalogue/PartPreviewRules.cs`, `godot/Scripts/Editor/PartPreviewRenderer.cs` | Radial preview faces out |
| `godot/Scripts/Editor/EditorCheck.Attach.cs` (new), `EditorCheck.cs`, `Boot/BootFlow.cs`, `godot/README.md` | `-harness editor-attach` |
| `tests/Periapsis.Sim.Tests/EditorAttachParts490Tests.cs` (new), `EditorPlacementTests.cs`, `tests/Periapsis.Data.Tests/AttachCompatibilityTests.cs` | Tests |
| `docs/plans/known-bugs.md` | Five entries removed, one added |

## Outcome

- Tests (install-backed, `PERIAPSIS_KSP_INSTALL` set): node sizes 1 against 3 and 1 against 4 are legal; an engine held upside down snaps to a tank's top node by its own top node and keeps the flip, upright it mates by its bottom node; the five shields are not stage actions and no other decoupler or clamp changes; the NERV's box bottom is -1.777 m against its bottom node at -1.778 m; of the 39 engines exactly the three stale ones were short, and after the merge none is more than 0.1 m short.
- Harness `-harness editor-attach` (low quality, temp saves and settings): passed. The flipped NERV hovers with `node_stack_top<-node_stack_top`, places on the tank's top node upside down; a size-0 probe core snaps to the shield's size-2 node and the shield has no stage; the pictures of `parachuteRadial`, `radialDrogue`, `RCSBlock_v2` and `radialDecoupler` face the camera (1.000 against 0.8, 0 , 1.0).
- Not done: radial symmetry and SPH rotations of the flipped part were not run in the harness (the rule is the same code with the frame rotation); the inflated shield's heat area is a known-bugs entry.
