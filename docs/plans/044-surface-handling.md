# 044-surface-handling.md — One answer to "what is this craft standing on"

## Goal

A craft rests on whatever is under it — terrain, a launch pad, a runway, a building roof — and the
game knows which, continuously, not only at the instant it arrives. Landing on a roof works. A rover
stops at a wall. Nothing falls through a surface it was moving toward fast enough.

---

## Problem

`042` and `042b` built the seam, the response maths and the resting-surface concept, and `042b`'s
spawn fix is verified working. Two behaviours still do not work, and measurement in the running game
points both at the same place: **detection reports penetration, but resting is the absence of
penetration.**

### Measured, 2026-09-24

| Case | Result |
|---|---|
| Rover spawned on the runway | **Works.** Rests `contact + AftClearance`, 0.79 m clear of `col_End09_Mesh`. |
| Rover resting on the runway, contacts detected | 3 of 8 spheres overlap `col_End09_Mesh` — **but** `resting surface : 0.000 m`. Never recorded. |
| Rocket dropped onto the VAB roof (×4, from 25 m, 8 m, 5 m, and from inside the bounds) | **Falls through.** Ends on `col_model_vab_exterior_ground_collider_v44` with `col_model_vab_exterior_main_v30` 98–103 m *above* it. |

### Why the resting surface is never recorded

`042b` records it in the touchdown branch of `ConsumePendingFacilityContacts`, which only runs when
`ObstacleContactResolution.Resolve` returns something other than `None`. That requires a real
penetration. But:

- The probe filters penetrations below **1 mm** as numerical noise (`VesselCollisionProbe.cs:177`).
- A craft *stably at rest* has essentially zero penetration — that is what resting means.

So the signal that would record the surface is exactly the signal a resting craft does not produce.
The record fires only during the frames a craft is being pushed out of geometry, and a craft held at
the right height by the terrain hold never is. This is a defect in `042b`'s own design, not in `042`.

### Why the roof does not stop a falling craft

Not yet separated into a single cause, and the plan should not pretend otherwise. Two candidates:

1. **Tunnelling.** A ~100 m fall reaches ~45 m/s; at 60 Hz that is ~0.75 m per frame against a thin
   roof shell. `Physics.OverlapSphere` samples discrete positions and sees nothing in between.
2. **Thin-shell penetration depth.** Even when a sphere does overlap a shell, `ComputePenetration`
   against non-convex geometry may report a depth below the 1 mm filter, or a normal that does not
   point out of the roof.

Both have the same root: **the detector asks "am I inside something *now*", which is the wrong
question for a moving craft and a degenerate one for a resting craft.**

### The deferral that is now due

`042` Decision 4 specified sweeping from the last known-clear pose, precisely so the vessel never
enters geometry and there is nothing to recover from. The implementation used
`OverlapSphere` + `ComputePenetration` instead. `042b` recorded this as a known deviation and
deliberately did not fix it, so that a regression in the resting-surface work would stay
attributable. That reasoning was sound and its term has expired: the deviation is now the blocker
for both remaining behaviours.

The ~30 `fix:` commits on this branch — `"skip tiny penetrations to prevent pad jitter"`,
`"no-bounce contact resolution"`, thresholds at 1 mm, 5 m, 20 m — are the cost of recovering from a
state the design meant to prevent. They are symptoms of this one choice, not thirty separate
problems.

---

## Solution

### Decision 1 — sweep from the last known-clear pose

Replace the overlap-and-recover probe with a swept query: for each collision sphere, `SphereCast`
from where it was when the craft was last clear of everything, to where the step has just put it.

- It cannot tunnel: the sweep covers the whole path, not two samples of it.
- It never starts inside geometry, so it does not need `ComputePenetration`, does not need a noise
  threshold, and cannot produce the degenerate normals that thin non-convex shells give.
- The invariant becomes **the craft never enters geometry**, so there is no penetration to recover
  from, and the jitter tuning it required can go.

The last-clear pose is per-craft, not per-sphere: a single pose the whole shape was known good at,
advanced every frame the sweep comes back clear.

### Decision 2 — resting is a query, not an event

Recording the surface at touchdown is the wrong trigger, because touchdown is an event and resting is
a state. Instead, ask every frame: **is there a supporting surface within a short distance below the
craft's underside?** A short downward sphere-cast answers that whether or not the craft is moving,
and it answers it for a craft that has been sitting still for a minute.

This also removes the quiet-step release counter `042b` added
(`FacilitySurfaceQuietStepsBeforeRelease`): the surface is whatever the downward cast currently
finds, so leaving it is simply the cast no longer finding it. Set-and-clear symmetry stops being
something to maintain and becomes a property of asking the question fresh.

The probe already distinguishes "measured, nothing there" from "did not measure" (`042b`), and that
distinction stays load-bearing — a craft must not be released because the probe was not running.

### Decision 3 — one supporting-surface concept, terrain included

`TryContactRadius` currently takes the greater of the terrain radius and a recorded facility surface.
With Decision 2 the facility half becomes a live query, and the two halves should answer the same
question in the same units: *the body-fixed radius of the surface under this craft*.

Terrain stays analytic — `SurfaceQuery` has the elevation sampler and needs no casting — so this is
not a merge of the two mechanisms, just an agreement on what they each return. The pad's live
resolution (`RestingSurfaceRadius`, kept from `042b`) already fits that shape.

### Decision 4 — fix what the sweep exposes, not more

Two things are known to be wrong but are out of scope here, and should stay out unless the sweep work
forces them:

- **`PinToRadius` omits `AftClearance`** where `PinToPad` applies it, so a craft landing away from the
  pad is buried by its own aft extent. Five tests assert origin-at-contact. That is its own plan.
  *(Done in plan 065.)*
- **The 042 probe reports its sphere centre as `ObstacleContact.PointBodyFixed`**, not the contact
  point. `042b` sidestepped it by recording the *corrected position's* radius instead. With sweeps
  there is a real contact point available, so this can be fixed honestly — but only if the resting
  logic actually needs the point.

---

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `unity/Assets/Periapsis/Scripts/VesselCollisionProbe.cs` | Rewrite | Swept queries from the last-clear pose; downward support cast; remove `ComputePenetration`, the 1 mm filter and the probe sphere. |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Resting surface from the reported support rather than from a touchdown event; retire `FacilitySurfaceQuietStepsBeforeRelease`. |
| `sim/Physics/ObstacleContact.cs` | Modify | A swept contact carries distance-to-impact rather than overlap depth; resolution stops at the surface instead of pushing out of it. |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | Report the supporting surface the probe found, so `Describe()` shows what the game believes, not only what a diagnostic ray finds. |
| `tests/Periapsis.Sim.Tests/ObstacleContactTests.cs` | Modify | Swept-contact resolution. |
| `tests/Periapsis.Sim.Tests/RestingSurfaceTests.cs` | Modify | Support-query semantics replace the quiet-step release tests. |
| `docs/09-simulation-core.md` | Modify | §6b: sweeps, and resting as a query. |

---

## Implementation Order

1. **Swept detection, contacts only.** Keep the existing resting-surface path untouched. The gate is
   that the runway and pad still behave exactly as they do now, and that the roof stops a falling
   craft. One behaviour gained, none changed.
2. **Support query.** Add the downward cast and report it. Still do not change what the session does
   with it.
3. **Resting surface from support.** Switch the session over; delete the quiet-step counter.
4. **Remove the recovery scaffolding** — the 1 mm filter, the probe sphere, the no-bounce special
   case — one at a time, checking the pad after each. These exist because of penetration recovery; if
   removing one changes behaviour, that is a finding, not a reason to put it back untested.
5. **Re-verify** the full table below with the harness.

---

## Verification

Every row is a `PeriapsisHarness` call now, so this is minutes rather than a manual session.

| # | Check | Expected |
|---|---|---|
| 1 | Launch to pad | `restingOnPad: True`, contact radius = pad deck. Unchanged. |
| 2 | Launch to runway | Craft clear of `col_End09_Mesh` by ~0.8 m. Unchanged from `042b`. |
| 3 | `PlaceOverFacility("VehicleAssemblyBuilding", 8)` | **Rests on the roof.** `resting surface` > 0 and within a metre of the roof's measured height. |
| 4 | Same from 200 m | Still rests on the roof — the tunnelling case. |
| 5 | Rover at rest on the runway | `resting surface` > 0 **while stationary**. This is the case that fails today. |
| 6 | Drive/slide off a roof edge | Falls to terrain; `resting surface` returns to 0 without a timer. |
| 7 | `PlaceBesideFacility` overlapping a wall | Pushed out laterally, not vertically. |
| 8 | Map view while resting on a roof | Not released; the probe is not measuring and the session knows it. |
| 9 | Frame time, rover with 8 spheres | No measurable regression. Sweeps are not free; report the number. |

Independent-answer check: row 3's roof height comes from the collision geometry via the harness, which
does not share code with the resting-surface path — so a frame or unit error cannot satisfy both.

---

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Rewriting detection while response is unverified. Response has *never* run correctly, so step 1 may expose defects in `042b` that look like sweep bugs. | **High** | Step 1 changes detection only and is gated on pad and runway being unchanged. Anything new that appears is in response, and is attributable because detection is the only thing that moved. |
| The last-clear pose has no valid value at spawn, or after a teleport. | Medium | Seed it from the current pose and treat the first frame as clear. A craft spawned inside geometry is a spawn bug (`042b` fixed the runway one), not something detection should paper over. |
| Sweeps cost more than overlaps, per sphere per frame. | Medium | 8 spheres, short sweeps, one layer. Measure (row 9) rather than assume; if it bites, sweep only spheres whose motion exceeds their radius. |
| Removing the 1 mm filter and no-bounce case re-introduces the jitter they were added for. | Medium | They were added for penetration recovery. Remove one at a time (step 4), checking the pad after each, so a regression names its own cause. |
| `col_model_vab_exterior_main_v30` may be an open shell with no underside, in which case a craft inside the VAB has nothing below it. | Low–Medium | Row 3 will say. If so, that is a geometry-source question for `042` Decision 1, not a detection bug — record it rather than working around it in the probe. |

---

## Future Enhancements

1. **Retire `PinToRadius`'s missing `AftClearance`**, with a decision about the five tests that assert
   origin-at-contact.
2. **Per-part contact instead of spheres**, using the collision meshes `042` Block 1 flags — matters
   for landing legs and for resting on an edge rather than a plane.
3. **Facility damage** — `17` §8.1's 76 destructible structures; `17` §10 item 4's undecoded
   `661100F7` payload is what would let a building's own impact tolerance decide the outcome.
