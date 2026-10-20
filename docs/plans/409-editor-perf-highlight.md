# 409-editor-perf-highlight.md - the editor with a 600-part craft (35 fps to 100+), thin translucent part highlights, and four small owner fixes (shared `sim/` and the Godot head)

**Status:** DONE (2026-10-20). Shared `sim/` and the Godot head (Unity frozen, ADR-017). Branch `409-editor-perf`.
**Fixes:** nothing in `known-bugs.md`.

## Problem (owner)

1. The owner's desktop runs the 600-part benchmark craft at 125 fps on the pad and 85 in flight but only **35 fps in the editor**, and **18 fps while dragging the whole craft** (plan 393's lift).
2. The editor's hover and selection outlines were opaque shells that did not read on a hollow or dark part; the owner wants them semi-transparent (the part visible through the tint) and a few pixels wide at any distance.
3. Small asks sent while this was in flight: a sky through the editor's doors, the hub camera following the waving flag (a regression of plan 398), the New Game flag button, and the difficulty list's wheel step.

## Method

New harness scenario `editor-perf` (`EditorCheck.Perf.cs`, `-perf-craft <file>`, run with `PERIAPSIS_FRAME_PROF=1`): the craft opened in the assembly building, then 240 frames each of idle, the pointer sweeping over parts (a new part under it every frame), and the whole craft lifted and moved in a circle. Per phase: wall frame mean, median and 95th percentile, GPU and renderer CPU time, draw calls, nodes and the profiler scopes (`ed.*`, new, in the editor's own `_Process` calls). Laptop, 1280x720, Low, vsync off, other processes running.

## Diagnosis (ms per frame, before)

| phase | wall | where it went |
|---|---|---|
| idle | 42 | `ed.action-groups` **25** (the hidden Action Groups panel built a signature string over every part, with a catalogue lookup each, every frame) and `ed.hover-outline` **8** (with nothing under the cursor the cursor was forgotten, so every third frame the ray was cast again over every mesh) |
| hover | 42 | the same, the cast itself 21 ms: `EditorPartModels.Meshes` walks every holder with engine child lists and `HasMeta` per node, then per mesh the transform, its inverse, the box and the visibility are read from the engine (about 2,000 meshes, 8,000 calls) |
| drag the whole craft | **97** | `ed.placement-hover` **53**: each frame the 600-entry part list was built, 600 ghost holders written, the floor placed from a walk of every ghost mesh (the box of each, and again because the hall clamp measured it too), and all of it again after a clamp; plus the action-groups 31 above |

The undo history poll was not a cost (0.03 ms): `MatchesState` stops at the first differing part. The stage analysis ran only when the staging signature changed (0.15 to 0.25 ms a frame for the signature). The part window, symmetry bar and tool strip are 0.02 ms. The GPU is 5 to 6 ms and constant.

## Change

Shared `sim/`:
- `EditorAssemblyDraft.Version`: the entries are a `VersionedList` (counts add, insert, remove, clear and every element write, which is how the draft edits a pose) plus a counter for stage count, symmetry groups, flag and restore. `EditorDraftState` remembers the draft and version it was last known equal to, so `MatchesState` answers by one compare and falls back to the full compare (and learns) only after a change.

Godot head:
- `EditorActionGroupsPanel.Refresh` does nothing while the panel is hidden and, when shown, only when the draft version, the group or the selection changed.
- Hover outline: an empty-space cursor no longer resets "cursor seen", so the cast runs once per cursor move, not every third frame.
- Ray cast: `MeshRayCast.StateEpoch` keeps each mesh's transform, inverse, box and visibility until `EditorScene.RayEpoch` changes (a rebuild, new poses, a part hidden, a deploy animation running); `EditorScene.PlacedMeshes(include)` keeps each part's mesh list per epoch; the per-mesh walk up the parent chain to test for a ghost is gone (a placed mesh is never a ghost).
- **The whole craft in hand is one rigid body**: the ghost holders hang under a pivot node; `SetGhostRigid` lays them out once (and takes the corner points of every mesh box once), `MoveRigidGhost` writes one transform; the hall clamp and the floor use those corners (min and max of some 15,000 points in managed code), and the floor node is written only when it moves.
- Highlight look: the `EditorScene` outline shader is blend-mixed at 0.55 opacity, depth not written, `OutlinePixels` 3 for selection and hover (was 5 and 4, opaque), screen-space constant at any distance as before. Colours unchanged (green root, blue hover, accent selection). The hub highlight (plan 381) was left alone: it is a different effect (an additive facility glow inflated by the mesh's size), which was not part of the request and reads fine.
- Editor sky: the `EditorCamera` environment is a `ProceduralSkyMaterial` day sky (saturated blue overhead, pale horizon, a far ground colour below it) instead of a flat colour; ambient light stays the flat colour of plan 383. The editor has no clock or sun of its own, so this is a fixed daytime sky, not the hub's scattering shell (that needs the body, its air and the sun). `PERIAPSIS_EDITOR_SKY=off` brings the flat colour back (the before pictures: `editor-sky-up.png` flat (25,31,38) against sky (48,109,208)).
- Hub camera: `SpaceCentreNodes.FacilityCentre` was the box of every mesh of the facility read afresh each frame, and the flag's cloth moves (plan 398). It is now computed once in the holder's space (skinned meshes left out) and carried by the holder's transform. Harness `camera` gets a 10 s drift check: 0.153 m before, 0 after.
- New Game flag button: the press handler logs and shows a message if the click sound or the picker throws (a press that does nothing says nothing); the `modes` scenario now clicks the button with pushed mouse events on the New Game page and on it again after the difficulty page, checks the picker is drawn over the menu and that choosing a flag shows it on the button.
- Difficulty list: `UiKit.Scroll` takes an optional wheel step; the difficulty list uses three rows (90 px) instead of the kit's 300 (the list is about 350 px tall, so that was nearly a page a notch). Every other kit list keeps the 300 px floor.

## After (same laptop, same craft, Low)

| | before | after |
|---|---|---|
| editor idle | 42 ms (24 fps) | **9.7 ms (103 fps)** |
| pointer over parts | 42 | **11.7 (85 fps)** |
| whole craft lifted and moved | 97 (10 fps) | **15.1 (66 fps)**, `ed.placement-hover` 2.4 |
| pad, same craft, same session | 22.6 (44 fps) | unchanged |

Idle script scopes are now under 0.3 ms; what is left of the 9.7 ms is the renderer (GPU 5 to 6 ms, 272 draw calls, 9,800 nodes). The editor is faster than the pad view on this laptop at Low.

## Not reproduced

The New Game flag button opens the picker for a pushed mouse click at 1280x720 and 1920x1080 on both page variants (the picture shows it drawn over the menu). The cause of the owner's report is unknown; the press now reports a failure instead of doing nothing, and the click check will catch a covered or lost handler.
