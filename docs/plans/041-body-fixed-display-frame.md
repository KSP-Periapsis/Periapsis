# 041-body-fixed-display-frame.md — Stop the ground shaking under a landed craft

## Goal

A craft sitting on the surface, and the ground it sits on, must be perfectly still. Today the
planet's rendered surface visibly shimmers against the runway and the craft at close range, which
makes surface play — rover driving in particular — unpleasant and makes any future surface-precision
work (EVA, landing gear, ground collision) untrustworthy. After this plan, everything within camera
range of a landed craft is stationary to sub-millimetre tolerance, and the fix does not regress the
orbital or map views.

## Problem

**Observed symptom.** Flight view, `WorldScale.Factor == 1`, one part parked on the runway. The craft
and the ground shake. The shimmer is most obvious at the runway edge, where stable man-made geometry
meets the wobbling planetary surface.

**Root cause.** Not a physics or arithmetic bug — the sim is stable and entirely double-precision.
This is a float32 scene-graph limit, and it has two independent contributions.

At `Factor == 1` the home body's mesh centre sits one body radius from the scene origin (measured
**600,118** display units) because the camera origin is a craft standing on that surface. float32 ULP
at 600,118 is **0.0625 m**. Every measured jitter amplitude was exactly 1–2 of those quanta:

| Quantity | Measured range | In ULPs |
|---|---|---|
| vessel absolute position | 0.0699 | 1 |
| vessel ↔ space-centre site | 0.125 | 2 |
| vessel ↔ runway | 0.0625 | 1 |

Contribution one — *surface objects placed through the body transform*. `BodyRenderer.TryPlaceOnBody`
runs `BodyFixedToMeshLocal` → `TransformPoint` → `InverseTransformPoint`; the first casts a
~600,000 **metre** body-fixed vector to float32 as its opening operation. The space-centre site was
worse still: parented under the body mesh, its small world position (~1,394) is produced by
*cancelling* two ~600,000-magnitude float32 vectors, so it inherited the full quantum despite its own
tiny magnitude.

Contribution two — *a lossy Kepler round-trip feeding the display origin*. The presentation snapshot
derived the primary vessel's inertial position via `state → elements → state`
(`TwoBody.ElementsFromState` then `StateFromElements`). For a landed craft those elements are
re-derived from the pinned physics state every single frame, and the pinned direction itself wobbles,
so the round-trip returns a different answer each frame. That value becomes `CameraOriginInertial`.
The craft hides it (in craft focus it is drawn at `vesselPos − origin` with both operands from one
snapshot, so the noise cancels exactly) but every body mesh is drawn at
`(stableBodyPos − noisyOrigin) × Factor` and inherits it wholesale.

**Already fixed on `039-ksc-site-flatten`** (contributions one and two, for the craft / site /
runway): landed craft now use the double-precision `(sim − origin) × Factor` path; the snapshot reads
the pinned physics position directly; the space-centre anchor is reparented off the body mesh and
driven per-frame in double. Vessel jitter measured **0.0699 → 2.8e-08**. Confirmed visually in the
Editor.

**What remains — the body mesh itself, and it is not fixable by better arithmetic.** Its display
position is `(bodyCentre − origin) × Factor`, which for a craft pinned at body-fixed point `P` equals
`−ToInertial(P, θ)` — magnitude 600,118, rotating with the body at ~175 m/s, i.e. **~2.9 m per
frame**. The mesh's own spin cancels the smooth part of that motion (which is why the ground looks
static), but cannot cancel the quantization residual, so the surface re-snaps across the 6.25 cm grid
dozens of times per frame.

The deeper constraint: at `Factor == 1` the ground under the camera is rendered as
`(−600,000) + (+600,000)` inside the GPU's float32 vertex transform. A 1:1 body-radius sphere can
never have a surface finer than 6.25 cm there, however precisely the inputs were computed.

**Why this matters.** It blocks credible surface play, and it will silently corrupt any future
surface-precision feature — landing gear contact, EVA foot placement, ground raycasts — by up to
6 cm per frame. `docs/19-camera-and-origin-contracts.md` §4 already names this as *"the structural
fix, not a tuning problem."*

Full measured diagnosis, the call-site inventory, and the ranked risk list live in
`docs/plans/known-bugs.md` under *"Surface render jitter at `Factor == 1`"*. Cite that; do not
duplicate it.

## Solution

Render in a **body-fixed display frame** when the camera is on a surface, instead of the inertial
frame.

Conceptually: project every sim position through the body's inverse rotation *before* the
`× Factor` float cast, so that display space rotates with the planet. For a craft pinned at
body-fixed point `P`, the body centre then projects to exactly `−P × Factor` — a **constant**. Its
float32 value never changes, so the surface quantization becomes *static* instead of time-varying,
and static quantization is invisible. Craft, runway and space-centre site are all fixed in body-fixed
coordinates too, so everything near the camera becomes genuinely stationary. Distant bodies appear to
rotate once per sidereal day — which is what the sky actually does when you are standing on the
ground.

This stays inside the existing architecture: still full-double, still one float cast, still
camera-relative. It changes *which reference frame* the final projection uses, not the discipline.

Key design decisions:

- **Gate on the signal that already exists.** `DemoFreePlaySession.EffectiveViewMode` resolves
  `Auto → Rover → Surface → Orbit` per frame. Do not invent a new mode concept. Note the live
  asymmetry between `Surface` and `Rover` predicates recorded in the known-bugs entry.
- **The rotation convention is already matched.** `BodyFixedFrame.ToInertial` uses `R_z(−θ)`
  specifically so a body-fixed surface point stays under the same texel as `BodyRenderer`'s Unity yaw
  `Euler(0, θ, 0)` after the Y↔Z swap. No new sign convention is required — but see the θ-precision
  risk, which is the single easiest way to make this worse rather than better.
- **One θ source, in double.** The display frame's rotation and its projection must both take θ from
  `BodyRecord.RotationAngleAt(ut)` in double. `RenderBodySnapshot.RotationAngle` is a `float` and θ
  grows unbounded; at UT ≈ 1e6 s its ULP is ~2e-5 rad ≈ **12 m of arc at 600 km**. Mixing the two
  would introduce a larger error than the one being fixed.
- **Suppress the mesh spin, do not delete it.** In surface mode the display frame carries the
  rotation, so `BodyRenderer`'s per-frame `Spin` yaw must be zeroed — but `Spin` is also the *scale*
  carrier and the parent of the water sphere and all three terrain patches. Zero the rotation only;
  leave the hierarchy intact.
- **Transition, do not switch.** The surface↔orbital boundary must not snap. Blend or choose the
  frame at a hysteresis boundary consistent with the existing LOD/space-line gating.

**Rejected alternative: camera-relative rendering.** Split the body centre into a hi/lo float pair
and perform the subtraction in the vertex shader (what Cesium and HDRP do). It is more thorough and
would give true sub-centimetre terrain rather than merely *stable* terrain, but it needs a custom
body shader and bypasses Unity's transform for the body entirely — a much larger deviation from how
this codebase works. Reconsider only if sub-centimetre absolute accuracy is ever required, rather
than stability.

**Precedent already in-tree.** `FlightGroundCollider` (plan 039d) is a body-fixed local frame,
recentred as the vessel drifts, at true metre scale and deliberately exempt from `WorldScale.Factor`.
`SurfaceModeController` (EVA, `G`) solves the same problem by swapping the whole scene and suspending
the solar-system renderers. Read both before designing; they encode decisions already made.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `unity/…/Scripts/DisplayScale.cs` | Modify | Add the body-fixed projection at the three `(float)(x * Factor)` cast sites; carry the frame's θ. Consolidate the duplicated Y↔Z swap while here. |
| `unity/…/Scripts/BodyRenderer.cs` | Modify | Zero the `Spin` yaw in surface mode; guard `skyPull` so it cannot relocate a body centre the frame assumes constant; verify size exaggeration is 1:1 at surface range. |
| `unity/…/Scripts/DemoFreePlayHost.cs` | Modify | Re-derive the space-centre anchor's rotation from the same double θ instead of reading `Spin.rotation`. |
| `unity/…/Scripts/PartVesselRenderer.cs` | Modify | Route through the new projection; share one `CameraLocalToDisplay`/`SimToUnityDir` with `PlaceholderRenderer`. |
| `unity/…/Scripts/PlaceholderRenderer.cs` | Modify | Same as above — it is the mutually-exclusive twin and must not diverge. |
| `unity/…/Scripts/SolarSystemCamera.cs` | Modify | `radialUp` is `-normalize(bodyCentreDisplay)`, which becomes constant in surface mode; confirm `pitch`/`yaw` semantics are still what we want, and check `SolarSystemCameraLateRig`. |
| `unity/…/Scripts/OrbitLineRenderer.cs` | Modify | Route the five projection sites through the new frame; the manoeuvre ghost path is the one orbit-family renderer not already suppressed at surface range. |
| `unity/…/Scripts/ManoeuvreNodeInteraction.cs` | Modify | Screen-space picking projects through `SimToDisplay` and must use the same frame as the lines it picks. |
| `sim/Presentation/RenderFrameSnapshot.cs` | Modify | `RotationAngle` is `float`; widen it, or stop using it as the surface-mode θ source. |
| `sim/Presentation/SimPresentationAdapter.cs` | Modify | Populate whatever θ representation the display frame consumes, in double. |
| `docs/19-camera-and-origin-contracts.md` | Modify | Record the body-fixed display frame as a contract alongside the existing origin invariants. |
| `docs/plans/041-body-fixed-display-frame-task.md` | New | Task doc for the implementing model, written when work starts. |

## Implementation Order

1. **Settle θ.** Decide the single double-precision θ source and thread it through the snapshot. Do
   this first and verify it in isolation — every later step depends on it, and getting it wrong
   produces a *worse* bug than the one being fixed.
2. **Add the body-fixed projection** to `DisplayScale` behind the `EffectiveViewMode` gate, with the
   inertial path unchanged. Consolidate the duplicated Y↔Z swap into it rather than adding a ninth
   copy.
3. **Bodies.** Zero the `Spin` yaw in surface mode, guard `skyPull`, confirm 1:1 exaggeration. The
   ground should stop moving at this point; verify before going further.
4. **Surface-attached objects.** Vessel renderers (both), the space-centre anchor and its rotation
   source.
5. **Orbit family.** The five `OrbitLineRenderer` projection sites, the manoeuvre ghost path, and
   node picking.
6. **Camera.** `radialUp`, `pitch`/`yaw` semantics, `SolarSystemCameraLateRig`.
7. **Transition.** Surface↔orbital boundary with hysteresis; verify no snap while climbing out.
8. **Contract doc**, then a measurement pass rather than a look-and-see.

## Verification

This must be **measured**, not eyeballed — the whole diagnosis rests on numbers, and a 6 cm residual
is easy to mistake for "fixed" by eye. Reuse the frame-recorder approach: an `EditorApplication.update`
hook sampling transforms over ~120 frames, reporting per-axis min/max range.

**Functional — parked craft on the runway, `Factor == 1`, 120 frames:**

| Quantity | Before this plan | Target |
|---|---|---|
| body mesh surface ↔ runway | 0.0625–0.125 | < 0.001 |
| vessel absolute position | 2.8e-08 (already fixed) | unchanged |
| body centre display position | changes ~2.9 m/frame | **constant** |

**Functional — driving.** Same measurement with the rover under throttle. The craft should move
smoothly in body-fixed space; the ground must stay still. This is the case that originally blocked
039's rover tests.

**Regression — must be checked, all are easy to break silently:**

- Orbital view and map view: bodies, orbit lines, Pe/Ap markers, node arrows and ghost previews all
  still render in the right places at `Factor == 1e-6`.
- Climbing out from the surface through the space line: no visible snap at the frame transition.
- Space-centre hub: the site sits on the ground, `HubCameraOrbit` still orbits the pad with a stable
  up-vector, and the craft on the pad is neither sunk nor floating.
- EVA surface mode (`G`): unaffected — it suspends the solar-system renderers, but confirm it still
  resumes cleanly.
- Manoeuvre node placement by click still lands on the drawn line (picking and drawing must share
  the frame).
- Sidereal rotation: from the surface the sky must still appear to turn, once per body day.

**Unit tests.** `sim/`-side only, where they belong: the θ source is single-valued and double
precision; `FromInertial(ToInertial(p, θ), θ) == p` round-trips within epsilon across a range of
large UT values (this is where the float-θ bug would show up); the body-fixed projection of a pinned
surface point is invariant as UT advances.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| θ taken from a `float` while projection uses double | **High** — ~12 m of arc disagreement, worse than the original bug | Step 1 settles one double θ source before anything else; add the large-UT round-trip unit test |
| Frame applied inconsistently — one call site missed | **High** — that object visibly rotates out of sync with the ground | The known-bugs entry has the full call-site inventory; work through it as a checklist, not from memory |
| `Spin` rotation zeroed but its scale/parenting role forgotten | **High** — water sphere and all three terrain patches vanish or mis-scale | Zero rotation only; leave the hierarchy and scale carrier intact |
| Space-centre site rotates off the ground | **High** — anchor rotation currently read from `Spin` | Step 4 re-derives it from the same double θ; verify hub mode explicitly |
| `skyPull` silently relocates a body centre the frame assumes constant | Medium | Step 3 guards it and asserts the body centre is constant in surface mode |
| Surface↔orbital transition snaps | Medium | Hysteresis at a boundary consistent with existing LOD/space-line gating; verify by climbing out |
| Size exaggeration not exactly 1:1 at surface range | Medium — terrain relief would not match `FlightGroundCollider`'s true-metre patch | Verify at step 3 before trusting any surface-precision feature |
| Ground is *stable* but still on a 6.25 cm grid | Low — invisible when static | Accepted. True sub-centimetre terrain needs camera-relative rendering; out of scope, recorded as the rejected alternative |
| Two renderer twins (`Part`/`Placeholder`) diverge | Low | Share one `CameraLocalToDisplay`/`SimToUnityDir`; change both in the same step |
