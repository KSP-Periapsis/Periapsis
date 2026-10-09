# 028 — Orbit line visibility (back-half-only bug)

**Status: FIXED.** Root cause identified and fix applied.
**Created:** 2026-09-06
**Part of:** 023-flight-hud-and-orbital-ops (carryover from 023d)
**Depends on:** 023d (orbit line renderer must exist)

## Goal

Orbit lines (both live vessel and ghost preview) are fully visible around the entire orbit,
with correct occlusion behind bodies. Currently the line is only visible on the hemisphere
facing *away* from the camera — the near side (between camera and body) is invisible.

## Problem

Documented as Bug 3 in `023d-manoeuvre-nodes-task.md`. Investigated 2026-09-05 via Unity MCP,
unresolved. Bugs 1 (shadow casting) and 2 (forward path cache bypass) were fixed but Bug 3
persists.

The shader uses `ZTest LEqual` + `ZWrite Off` in the transparent queue. Bodies render opaque
first and write depth. Expected behaviour:
- **Far side** of orbit (behind body) → fails depth test → occluded ✓
- **Near side** (between camera and body) → passes depth test → visible ✓

Observed behaviour is the **opposite**: near side invisible, far side visible.

## Root cause

**`LineRenderer.loop = true` + `useWorldSpace = false` + shared oversized position buffer.**

The orbit line positions are computed correctly (same formula as the ghost line, which works).
The body shader is in the `Geometry` queue (renders before the orbit line's `Transparent+10`),
so depth testing is not the issue — confirmed by `ZTest Always` not fixing the near side.

The actual cause is Unity's `LineRenderer.loop` property combined with `useWorldSpace = false`:
when the loop flag is set, the LineRenderer's internal mesh generation and/or bounds computation
produces incorrect results, causing the near-side half of the orbit to not render. The ghost line
works because it uses `loop = false`.

Additionally, `SetPositions(Vector3[])` (single-parameter overload) was called with a shared
`_projectBuffer` that may be larger than the valid data (grown for a previous frame's larger
orbit). The two-parameter overload `SetPositions(Vector3[], int)` passes the exact count.

## Fix applied

1. **`DrawForwardSegment`**: when `loop = true`, manually close the loop by duplicating the first
   point at the end of the position array. Set `line.loop = false`. Use `SetPositions(buffer, count)`
   to pass the exact valid count.
2. **`ProjectRelative`**: same fix for body orbit lines (also used `loop = true`).
3. **`OrbitLine.shader`**: added `Cull Off` defensively against winding-order flips on looped geometry.

## Done when

- [x] Root cause identified and documented
- [x] Orbit line visible on both near and far sides of a body in map view (verified live, plan 109: `Kerbal X` in a 100 km
  circular orbit, map view, capture `unity/Temp/captures/capture-028-map.png`)
- [x] Far side still correctly occluded (line behind body is hidden) (same capture: the arc behind the globe is not drawn)
- [x] No regression on ghost line rendering (plan 109: a +400 m/s prograde node draws its ghost orbit,
  `capture-028-ghost.png`)
