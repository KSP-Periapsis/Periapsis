# Plan 1509: simpler building meshes by on-screen size (measured: not worth enabling)

**Branch:** `1509-building-lod`. Task doc: `1509-building-lod-task.md`. Owner approved (plan 1503's building proposal).

## Problem

Plan 1503: the hub's buildings carry about 180 k triangles (22 % of the hub's primitives) at 660 to 1500 m from the default camera.

## Change

`MeshLod.Apply` (`godot/Scripts/MeshLod.cs`): a facility object's `ArrayMesh` goes through `ImporterMesh.GenerateLods(25, 60)` once, when `FacilityTreeBuild` builds it (`generateLods: true` for the space centre's roster and props), and the renderer picks the level by screen-space error (`Viewport.MeshLodThreshold`, set to 2 px; `PERIAPSIS_MESH_LOD_THRESHOLD` overrides). Meshes with a `ShaderMaterial` surface (ground splat, custom arrays) and meshes under 300 triangles are left alone; collision comes from data, not from these meshes. All facility levels use it (the roster builds every prefab through the same path). **Off by default** (`PERIAPSIS_BUILDING_LOD=1` turns it on), see Outcome.

## Outcome

Hub default camera, `-harness tour -tour-ab-only zzzz -tour-shadow-distance 5000`, 1920x1080, vsync off, `PERIAPSIS_FRAME_PROF=1`, one Godot process at a time, three alternating pairs, threshold 2 px. Median over the run, ms:

| | GPU ms (3 runs) | frame ms (3 runs) | primitives |
|---|---|---|---|
| Medium off | 7.60 / 7.81 / 8.21 | 9.52 / 9.52 / 9.52 | 694,433 |
| Medium on | 7.83 / 8.16 / 7.80 | 9.72 / 10.42 / 9.81 | 638,669 |
| High off | 11.34 / 11.35 / 11.35 | 12.78 / 12.85 / 12.75 | 694,433 |
| High on | 11.21 / 11.59 / 11.46 | 12.96 / 12.96 / 12.96 | 638,669 |

One-off build cost: 53 meshes converted (121,402 triangles at full detail, 26,323 at the coarsest level), 1.27 to 1.41 s on the main thread while the facilities build. Primitives by threshold (Medium): 694k off, 661k at 1 px, 639k at 2 px, 593k at 4 px, 538k at 16 px; GPU time stayed 7.3 to 7.5 ms in all of them.

Result: 8 % fewer primitives, **no GPU gain** (the hub is bound by the ground and fill, not by building vertices) and a frame time 0.2 to 0.3 ms worse (more mesh data, LOD selection per instance), plus 1.3 s of load. Not enabled. A faster conversion would not change the verdict, since there is no frame gain to pay for it.

Fidelity (Medium, identical camera pose, 1 px): hub picture against the off build, mean absolute difference 0.005 / 255, 0.012 % of pixels over 8. At 4 and 16 px the camera orbit of the run differed (it turns with real time), so those pictures cannot be diffed pixel-wise; the 16 px picture looks right at the hub's size. A zoomed close-up of the R&D building was not taken, since the feature is off; Godot picks the full mesh when the error in pixels is under the threshold, so close-ups use level 0 by construction. Pictures: session scratchpad `out/off_q1_a`, `out/on_q1_a`, `out/t4_q1`, `out/t16_q1` (`hub-view.png`).

Harness: tour rows carry `buildingLod` (meshes, triangles, ms, enabled).
