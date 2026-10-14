# 224-splat-metre-tiling.md — Space-centre ground splat tiles per metre, not per mesh UV

**Status:** DONE (2026-10-14). Ground splat textures tile per metre in the site plane; splat tarmac is 76.8 texels/m on all 27 splat submeshes (was 0.5–19.4).
**Branch:** `224-splat-metre-tiling`
**Fixes:** known-bugs "Space centre: open-ground asphalt looks low resolution".

## Goal

The open asphalt of the space-centre ground is as sharp as the paving around the buildings, and has the same grain
on every ground mesh (runway, aprons, fillers, crawlerway).

## Problem

Measured live (2026-10-14, flight scene at the site, Unity MCP; triangle-area ratio of UV0 to world area per
submesh, times the tiling, times the texture width):

| Surface | Texture | Tiling | Texels / metre |
|---|---|---|---|
| Runway `Section1..4`, `End09`, `End27` splat tarmac | asphalt 256² | `_Tiling` 0.3 on UV0 | **0.5** |
| Fillers, crawlerway, R&D / SPH / tracking / crew / control ground splat | same | same | 1.8 – 4.8 |
| VAB ground / launch-pad ground splat | same | same | 12 – 19 |
| Paving around buildings (`_MainTex`, same 256² asphalt, Standard / original path) | same | texenv 1 | **60 – 65** |

`Periapsis/GroundSplat` (`unity/Assets/Periapsis/Shaders/GroundSplat.shader`) samples tarmac and both grasses at
`uv0 × tiling`. The splat meshes' UV0 density differs by ~40× between meshes, so the same scalar gives wildly
different grain; on the runway one texel covers 2 m.

If instead the three tiling scalars are read as repeats **per metre** in a horizontal plane, `_Tiling` 0.3 gives
0.3 × 256 = **77 texels/m on every mesh**, in line with the 60–65 of the non-splat paving that uses the same texture.
The grass scalars read the same way give plausible values too (near grass 0.5 → a 2 m repeat of a 2048² detail
texture; far grass 0.005 → a 200 m repeat), whereas on UV0 the far grass factor is meaningless across meshes. The
material also carries planet-terrain scalars (`_deepStart`, `_steepPow`, …), which belong to a terrain shader family
that maps by position rather than by mesh UV. Hence: the scalars are per-metre planar tiling. Confidence **[P]**: this
is a consistency argument over measured densities, not an observation of the reference's shader.

## Solution

1. **A site frame for shaders.** The ground is under `KSC_Site` (`SpaceCenterController._siteRoot`), whose lossy
   scale is fitted to `WorldScale.Factor` every frame, so site-local units are metres and site-local Y is up. The
   anchor is camera-relative, so world position cannot be used for texture coordinates (it swims and is scaled by the
   world factor). `SpaceCenterController` publishes `_siteRoot.worldToLocalMatrix` as a global shader matrix
   (`_PeriapsisSiteWorldToLocal`) just before each camera culls (`Camera.onPreCull`), so the matrix matches the
   transforms that camera renders. Clear it to identity when the site is destroyed.
2. **Planar sampling in `GroundSplat`.** Both the ForwardBase and ForwardAdd passes compute the site-local position
   of each vertex from the global matrix and sample tarmac, near grass and far grass at
   `siteLocal.xz × their tiling`. The blend mask keeps UV1 (unchanged). Leave a shader comment with the measured
   reason and the [P] label.
3. **Harness: `GroundTexelDensityReport()`** on `PeriapsisHarness` — for every renderer using `Periapsis/GroundSplat`
   and every renderer whose main texture is an asphalt/concrete texture, report texels per metre for the tarmac/main
   texture: UV0-based (as the shader did before) and planar (`tiling × width` for the splat). One line per renderer
   plus a min/median/max summary per group. This is the acceptance instrument.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `unity/Assets/Periapsis/Shaders/GroundSplat.shader` | Modify | Planar site-frame sampling for the three detail textures in both passes |
| `unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterController.cs` | Modify | Publish the site world-to-local matrix per camera |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | `GroundTexelDensityReport` |
| `docs/TESTING.md` | Modify | One line listing the new harness method |
| `docs/plans/known-bugs.md` | Modify | Delete the entry |

## Implementation Order

1. Harness report (milestone 1, own commit): measures the current state.
2. Site matrix + shader change (milestone 2, own commit).
3. Live check: report and close renders of the runway and an apron, before/after.

## Verification

| Case | Expected |
|---|---|
| `GroundTexelDensityReport` before | splat tarmac 0.5–19 texels/m (matches table above) |
| after | splat tarmac planar 76.8 texels/m on every splat mesh |
| Close render of runway asphalt at ~10 m | grain visible, comparable to apron paving |
| Pan the camera / fly away | texture does not swim along the ground |
| Unity console | 0 errors after refresh |
| `dotnet test Periapsis.sln` | green (no sim change expected) |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Sloped / vertical faces of splat meshes (embankments) stretch under XZ projection | Low | Ground meshes are near-flat; check renders of the pad embankment |
| Mesh-to-mesh grass seams that UV0 hid now line up differently | Low | One shared frame makes adjacent meshes continuous, which is better than before |
| Matrix stale for a camera rendering before `onPreCull` | Low | Set in `onPreCull` for every camera |
| The per-metre reading is wrong | Medium | [P]; a shipped-game close-up of runway asphalt would settle it |

## Future Enhancements

1. Confirm against a shipped-game close-up of the runway at a known camera height.

## Outcome

Implemented by Sonnet (harness report, site matrix, shader); `CaptureGround` added to the harness during review because
`CapturePart` renders a part in isolation and nothing captured the ground up close. Live (flight scene, `Aeris 4A` on the
runway, sun 40°): `GroundTexelDensityReport` gives splat UV0 n=27 min 0.5 / median 2.4 / max 19.4 texels/m, and planar
76.8 on all 27 submeshes; non-splat paving median 63.4. `CaptureGround("…", 2, 35, 0, 15)` with the old shader swapped
in shows smeared asphalt; with the new one the grain matches the painted markings. The grass strip beside the runway
is textured and lit. Unity console: 0 errors. Not checked: a shipped-game close-up (the per-metre reading stays [P]).
The black sky and dark distant terrain in daylight captures belong to the `backlog/atmosphere-rendering.md` stub.
