# 1463: EVA construction follow-ups (surface mounts, the drawn model)

**Status:** DONE 2026-11-04 (owner pre-approved). Follows plan [1460](1460-eva-construction.md). Godot head and `sim/`.

## Problem

1. Plan 1460's Outcome says a part attached in EVA construction "is drawn as the head's stand-in box until its model is built".
2. Surface mounts were left out: `AttachPartToSurface` existed and was tested at the rules level only, and the part window never offered it.

## 1. The drawn model

Measured, not assumed. `-harness science -science-script construction` now reads, through `OtherVesselNodes.NodesFor` and `VesselNodes.PartHolder`, what every part it attaches is drawn as: whether the holder contains the `placeholder` node of `VesselNodes.BuildTemplate` and how many meshes it carries. Result: **no placeholder.** The strut joined by a stack node draws its real model (one flattened mesh), the strut joined by the surface too, and **181 of 181** storable parts of the install that accept a surface mount on the cockpit draw their own model, none the stand-in. A new part goes through the same `InstancePart`/`BuildTemplate` path as every part of a built craft (the catalogue, the model resolver and the shared template table are the controlled vessel's), so there is no head code that draws a box for a new part. The Cubic Octagonal Strut is itself a cube of open struts, which is what the 1460 picture showed. `[H]` the 1460 note was that cube read as the stand-in. The check stays in the harness (`the attached strut is drawn with its own model, not the stand-in box`, `every storable part that joined the craft is drawn with its own model`) so a real placeholder fails the run. No head change was needed.

## 2. The surface mount (public wiki "EVA Construction Mode", `[P]`; the rules are the editor's: `EditorSurfaceAttach.EvaluateMount`)

- A carried part whose attach rules allow a surface (rule 1 and a `node_attach`) is offered **"Attach X (on the surface)"** in the window of any part that accepts surface attachments (rule 3). A picked-up part is offered **"Put X on the surface"** the same way. Parts that cannot mount on a surface are not offered it. The action ids are `construct.attach:<slot>:surface` and `construct.moveto:surface` (`DemoFreePlaySession.ConstructionSurfaceKey`).
- The gates are the ones of a stack mate (mode, engineer, reach, mass limit); the graph's rule is `PartAttach.PlanSurface`; a refusal changes nothing.
- **Where on the part (`[H]`, our choice).** The original aims with the cursor and a part window has none: the point is where a line from the person to the part's centre first meets the part's box (`SurfaceHitTowardPerson`, the drag-cube box), the face normal squared to the part's axis by `EditorSurfaceAttach.SquareNormalToAxis`; the part's pose is `EditorSurfaceAttach.GhostPose` at roll 0. A gizmo for offset and roll stays out of scope (as in 1460).
- A surface link leaves the parent's links alone, as a craft file does (`PartAttach.Attach`, `surface: true`); a move within a craft keeps the part's id, a move onto another craft gives it a new one, as for stack nodes.

## Not done

The editor gizmo (offset, rotation, choosing the point under a cursor), symmetry, parts that cannot be handled in space, ground parts, welding (unchanged from 1460).

## Tests

3 new Sim tests in `EvaConstructionTests` (28 in the class): the part lands on the side of the tank that faces the person with a surface link, mass and slots right; the window offers the surface only to a part that can mount on one and the action runs through the part menu, a part with no surface node is refused with the list unchanged; a picked-up part is put down on a surface of another part and keeps its id. The harness checks above (31 of 31).

## Outcome (2026-11-04)

Quick tier and targeted tests: see the task doc. Harness `-harness science -science-script construction -sun-elevation 70`: exit 0, 31 checks, 0 failed.
