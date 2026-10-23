# Plan 528: the relay dish would not surface mount, and a surface-mounted antenna showed a free node

**Source:** owner reports 2026-10-23 (editor): (1) the Communotron 88-88 (`commDish`) cannot be surface mounted; (2) the Communotron 16 (`longAntenna`) mounts, but once placed shows a green (free) node.

## Diagnosis

1. The rules allow it: `commDish` has `attachRules = 1,1,0,0,0` and a `node_attach`; a catalogue-wide check (225 parts with a surface node and rule position 1) mounts every one on a tank. The fault is the hover. A stack snap is tried first (any free node within 90 px on screen) and the dish's only stack node (`node_stack_bottom`) lies on its `node_attach`, so a free node of the pod or tank anywhere near took the part before the hull under the cursor did. Reproduced with `editor-nodes` (aim at the pod: `candidate=0/node_stack_top<-node_stack_bottom`).
2. `node_stack_bottom` and `node_attach` of both antennas are one point, the one pressed on the hull. The placed part's surface node was already skipped, but its stack node at the same point was listed as a free node (green when the held part could mate there).

## Change

1. `EditorPlacement.IsRadialFirst` (every stack node of the part is on its surface node) and `SurfaceBeatsFarStackMetres` (0.25 m, [H]): for such a held part the hover tries the surface mount first when the nearest stack snap is farther than that. A part held right at a node still stacks.
2. `EditorPlacement.IsStackNodeUsedBySurfaceMount(entry, part, node)`: a stack node of a surface-attached entry that lies within 1 cm of its `node_attach` is used. The controller's markers, `FindStackCandidate` (no snap onto it) and the harness's expected markers skip it. A stack node elsewhere on a surface-mounted part is shown as before.
3. `tests/Periapsis.Sim.Tests/SurfaceAttach528Tests.cs` (install-backed): every part whose rules allow a surface attach and that has a `node_attach` can be mounted (225 of 225); for every such part mounted on a tank, a stack node is "used" exactly when it is on the surface node; `commDish`/`longAntenna` are radial-first, a tank and a decoupler are not.
4. `editor-nodes` with `PERIAPSIS_NODES_SURFACE=1` runs only the pod, tank and the two antennas: each must hover as a surface mount, and no marker may sit on the stack node its mount uses.

## Outcome

- 49 targeted tests pass (the new ones, editor placement, attach, `NodeMarkers525`).
- Harness `editor-nodes` with `PERIAPSIS_NODES_SURFACE=1`: both antennas hover as `node_attach<-node_attach surface`, `markersOnUsed` 0 for both; passed. (Before the change the dish hovered as a stack snap.) The full `editor-nodes` scenario fails its first colour check at distance 9 (`match 0.65`) at the 960x600 harness resolution (seen before the hover change; not compared with a baseline worktree, not investigated here).
