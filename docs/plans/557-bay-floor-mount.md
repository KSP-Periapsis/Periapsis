# Plan 557: a surface mount works on a service bay's floor and roof, and a picked-up bay keeps its state

**Source:** owner reports 2026-10-23: (1) parts can be placed on the sides and roof of an open service bay but not on the floor; (2) a part mounted on the inner roof attaches to the part above the bay, not the bay; (3) picking up a bay with an item inside closes its doors and the item disappears.

## Diagnosis

1. `EditorSurfaceAttach.Resolve` snaps the azimuth on a "round hull" hit (an end cap counts) and re-probes the mesh from 5 m above the snapped point, against the normal. For a face whose normal lies along the bay's axis (floor, roof) that re-probe starts outside the shell and hits the shell's outer cap, so the hit jumped to the outside. A re-probe is meant to follow a slope by millimetres.
2. The bay has no cap faces of its own at its inner nodes: the visible roof and floor are the end faces of the parts stacked on the inner nodes, so the cursor hit belongs to those parts and the mount became their child.
3. The hand's ghost was built with default model state (doors closed) and ignored the picked-up entries' launch choice. The draft itself keeps the settings and the children through a pick-up (plan 526's shell clear applies only to entries with a fairing).

## Change

- `EditorSurfaceAttach.ReprobeMaxShiftMetres` (0.1 m, [H]): a re-probe that lands farther than that from the snapped point is ignored.
- `EditorPlacement.IsCargoBay` and the controller's `FindEnclosingBay`: a surface hit whose normal is along a placed bay's axis and whose point lies in the bay's hollow (between its end nodes, inside its hull radius) is credited to the bay: the bay is the parent and the mesh probe is skipped (the bay has no face there).
- `EditorScene.SetGhost`/`SetGhostRigid` take the deploy fraction per ghost part; the controller passes each picked-up entry's own launch choice (`GhostDeploy`), so an open bay stays open in the hand and what is inside is seen.

## Tests

`tests/Periapsis.Sim.Tests/BayFloor557Tests.cs`: an axial inner floor hit is not thrown onto the outer cap by the re-probe; only a part with `ModuleCargoBay` is a bay; an open bay with a child keeps its deploy choice and the child (parent id) through `DetachBranchBreakingSymmetry`.

## Outcome

- 54 targeted tests pass (the new ones, 353, editor placement, 528). Sim builds for net8.0 and netstandard2.1; `godot/` builds.
- Not run in the harness: the bay-credit and ghost-deploy changes are in `godot/` code that only the live editor reaches. The stack-snap rule (a held stack part at the inner node still snaps) is untouched. Candidate follow-up if the owner still cannot mount on the floor: a non-radial-first part near bottom2 takes the stack snap first (plan 528 tries the surface first only for radial-first parts).
