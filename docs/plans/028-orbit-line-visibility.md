# 028 — Orbit line visibility (back-half-only bug)

**Status: INVESTIGATION.** One known rendering bug, root cause unknown.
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

## Hypotheses to investigate

1. **Render order / queue issue.** The orbit lines may render *before* the body despite being
   in the transparent queue. If the body hasn't written depth yet when the line renders, the
   line's depth test passes everywhere — but then the body overwrites it on the near side
   (opaque, closer to camera). The far side survives because the body doesn't overdraw there
   (the body's back faces are culled).

2. **LineRenderer sorting.** Unity's `LineRenderer` in the transparent queue may sort by
   centroid rather than per-vertex depth. If the orbit line's centroid is behind the body,
   the entire line could sort after the body and render first (before the body writes depth
   on the near side).

3. **Camera clear flags / depth buffer.** If the depth buffer is cleared between the opaque
   and transparent passes, the orbit line has no depth to test against.

4. **Orbit line geometry.** The line positions may be computed incorrectly on the near side —
   e.g., a sign error in the floating-origin offset that places near-side vertices behind the
   body in clip space.

## Approach

1. Reproduce in Unity with a single vessel in low orbit, map view, camera looking at the body.
2. Use Frame Debugger to check: when does the orbit line render relative to the body? What
   depth values are in the buffer at that point?
3. Test hypothesis 1: force the orbit line to render in a later queue (e.g., `Overlay`) and
   check if the near side becomes visible.
4. If it's a render-order issue, fix with `Material.renderQueue` or a custom pass.
5. If it's a geometry issue, fix the position computation.

## Done when

- [ ] Root cause identified and documented
- [ ] Orbit line visible on both near and far sides of a body in map view
- [ ] Far side still correctly occluded (line behind body is hidden)
- [ ] No regression on ghost line rendering
