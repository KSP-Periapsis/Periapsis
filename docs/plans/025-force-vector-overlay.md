# 025-force-vector-overlay.md — Force and torque vector overlay

**Status: implemented.** Committed in `01ae2ce`. Per-source force and torque reporting (drag/lift split, the three control-torque components, thrust vs aero acceleration), `VesselForceSnapshot` carried out of the substep loop, gravity recomputed at the adapter, and `ForceVectorOverlay` on `F10` with the plan's palette and log scaling.
**Frame convention CONFIRMED 2026-09-03.** The plan's own stated test — gravity's direction, chosen
because a bad conversion is uniform and would therefore make *every* arrow wrong together — was run
in the editor: the white arrow points at the planet's surface. That validates the world-frame force
path end to end (Y-Z swap, then `InverseTransformDirection` into vessel-local space), and since
thrust, drag and lift travel that same `UpdateForceArrow` code, it validates their directions too.
**What it does not cover, and neither does any other editor check yet:** torque arrows take a
different route (body-frame axis used directly, no swap), and gravity acts *at* the centre of mass,
so its application point is the origin and cannot exercise the application-point mapping at all —
which is exactly where the mirrored `(T x F)` defect below lived. Both of those rest on unit tests
rather than on eyes.
**Verification still open:** drag growing with speed and opposing velocity on ascent, wheels-only
showing blue without yellow, and the no-leaked-GameObjects check across scene loads.
**Readability pass, 2026-09-03:** arrow width 0.1 to 0.35 display metres (a serialized field), and
arrows plus their labels now draw through solid geometry using the CoM/CoT markers' existing
`Periapsis/DebugMarker` shader — most of the interesting vectors originate inside the hull, so an
occluded overlay hid the arrows it exists to show. Note for anyone changing the palette: that
shader's fragment returns `_Color` and ignores vertex colour, so `LineRenderer.startColor` no longer
tints anything and the colour must be set on the material.

**Found while testing it, and fixed in the same commit:** the application point used `(T x F)` rather than `(F x T)`, mirroring every force through the centre of mass; body-frame aero was stored in world-frame snapshot fields; arrows were parented to the scene root; and `LineRenderer.useWorldSpace` was left at its default of `true`. Each was invisible to the delegated work's own tests — the frame risk the plan rated **High** is exactly where three of the four landed.
**Created:** 2026-09-02
**Depends on:** 024 (the substep capture mechanism it reuses), 021b (the aero path it splits)

## Goal

Press a key in flight and see, drawn on the craft, every force and torque acting on it: thrust,
drag, lift, gravity, and the three sources of control torque, each in its own colour, each anchored
where it actually applies, with its magnitude in newtons alongside. Debugging flight dynamics stops
being an exercise in reading numbers out of a log and inferring what the vessel is experiencing.

## Problem

**Observed symptom.** There is no way to see what is pushing the craft. `DebugOverlay` shows scalar
state (altitude, speed, throttle, TWR) and `PartVesselRenderer`'s `L` markers show two *points*
(centre of mass, centre of thrust), but nothing shows a single force. Diagnosing anything
directional — a craft that will not hold attitude, thrust that fights its own torque, an aero moment
that flips a rocket — means adding a temporary `Debug.Log`, reading it back, and reconstructing the
geometry mentally. Two defects in plan 024 were found exactly that way, and one of them (a gimbal
deflection whose sign opposed its own commanded torque) would have been *visible at a glance* as an
arrow pointing the wrong way.

**Root cause of the gap: the quantities are computed and then summed away.** Nothing is missing from
the physics; everything is missing from the interface to it.

| Quantity | Where it is computed | What escapes the step |
|---|---|---|
| Drag (per part) | `VesselAeroSampler.Sample` | summed into `VesselAeroResult.NetForce` |
| Lift (per part) | same, via `LiftingSurfaceSampler` | summed into the *same* `NetForce` — drag and lift are not separable at the boundary today |
| Aero torque | same | summed into `NetTorque` |
| Thrust | `PoweredPhysics.StepWithAttitude` | folded into one `ExtraAcceleration` (thrust + drag together) |
| Reaction-wheel / gimbal / RCS torque | `FlightControls.ControlTorque` keeps all three apart | returned only as `rw + gimbal + rcs` |
| Gravity | the integrator, from `mu/r²` | nothing, but it is trivially recomputable from position and `mu` |

**Why this matters.** Flight dynamics is the part of this engine with the most opportunity for a
plausible-looking wrong answer: a sign, a frame, a lever arm, a double-counted term. Plan 021's own
notes record several. A force overlay converts that class of bug from "derive it from numbers" to
"look at it", and it is the cheapest permanent instrument the project could add for the work that
remains (023b hold modes, 023c docking, 024's remaining polish).

## Solution

**Carry per-source vectors out of the step the way 024 carried the gimbal deflection.** That
mechanism already exists and works: values captured in `FlightSession.AdvancePowered`'s substep loop,
held on the session, read by `DemoFreePlaySession`, placed on `RenderFrameSnapshot` by
`SimPresentationAdapter`, consumed by `PartVesselRenderer`. This plan repeats that path for a
group of vectors instead of two scalars. Nothing about the physics changes.

**Split what is currently merged, at the source.** Two changes go deeper than plumbing:

- `VesselAeroSampler` must report drag and lift separately rather than accumulating both into one
  `NetForce`. They are separate physical effects with separate diagnostic meaning, and merging them
  is a decision of convenience in the current code rather than a requirement.
- `ControlTorque` must report its three components alongside their sum. They are already computed
  as separate locals; only the return type is lossy.

**Anchor each vector where it applies, not at the origin.** A force drawn at the centre of mass
cannot show whether it produces a moment, which is most of what one wants to see. So each vector
carries an application point in the vessel body frame:

- thrust at the engine mount (the gimbal mounts 024 already builds carry exactly this position),
- aero force at its effective centre of pressure, derivable from the net force and net torque the
  sampler already computes,
- gravity at the centre of mass, which is where it acts,
- control torques have no application point — they are free moments and draw as axis arrows through
  the CoM, visually distinct from the force arrows.

**Scale logarithmically, and label.** Thrust on a stock launch is ~10⁵ N while pad drag is ~10⁰ N.
A linear scale renders every arrow except thrust invisible, which is the failure mode that makes
this kind of overlay useless. Arrow length is a log function of magnitude between a floor and a
ceiling, so a 1 N force and a 200 kN force are both visible and their *order* is still readable; the
numeric label carries the true value, because a log-scaled arrow must never be read as a quantity.
State the mapping on screen once, so nobody mistakes the picture for a measurement.

**Colour by kind, fixed and documented.** The palette is part of the interface, not decoration:

| Vector | Colour | Note |
|---|---|---|
| Thrust | orange | at each engine mount, along the deflected thrust direction |
| Drag | cyan | opposes airflow |
| Lift | green | perpendicular component |
| Gravity | white | at CoM |
| Reaction-wheel torque | blue | axis arrow |
| Gimbal torque | yellow | axis arrow — pairs visibly with the orange thrust arrow that produces it |
| RCS torque | magenta | axis arrow |

Yellow-against-orange is chosen deliberately: seeing gimbal torque next to the thrust vector that
causes it is the case this overlay most needs to make legible.

**Follow the CoM/CoT marker precedent for drawing — but not its key.**
`PartVesselRenderer` already creates per-vessel debug marker GameObjects, holds them in dictionaries
keyed by vessel index, shares one visibility flag, and toggles via
`Keyboard.current`/`wasPressedThisFrame`. This overlay is the same shape: arrow objects per vessel,
one visibility flag, own toggle. Do not invent a second mechanism beside it, and do not extend
`DebugOverlay` — that owns scalar text and this is world-space geometry.

**The toggle is `F10`, and the reasoning is not arbitrary.** `docs/plans/023-flight-hud-and-orbital-ops.md`
§3 holds the project's flight key census and reserves `J`/`L` for translate-left/right in 023c. It
also records that the CoM/CoT toggle's current `L` binding *is a live conflict in flight* — "`L` must
be rebound first" — and that 023c moves that toggle to `F9`, on the stated grounds that no function
key is bound anywhere in the project, which keeps every letter available for flight controls. This
overlay takes the next key in that same block, `F10`, so debug instrumentation sits together and no
letter is consumed. The census lists `B F O P U`, digits and the remaining function keys as free;
anything else is spoken for.

**The `L` → `F9` move belongs to 023c, not here.** It is recorded in the umbrella and assigned to
023c's host block. This plan must not do it — two parts editing the same binding is how a census
stops being true — and must not assume it has already happened. `F10` is unaffected either way. Note
also that the assembly building's markers are toggled by a toolbar button
(`EditorToolStrip` → `EditorPreviewRenderer.ToggleDebugMarkers`), not a key, so nothing there is
affected by any of this.

**Cost.** Capturing the vectors is a handful of struct copies per substep on a path that already
allocates a snapshot per frame; it is not worth making conditional on the overlay being visible, and
a conditional capture would add a branch to the hot path plus a mode where the data is stale. Carry
it always, draw it only when asked.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Aero/VesselAeroSampler.cs` | Modify | Report drag and lift (force and torque) separately instead of one merged `NetForce`/`NetTorque`; keep the sum for existing callers |
| `sim/Physics/FlightControls.cs` | Modify | `ControlTorqueResult` reports the wheel / gimbal / RCS components beside their sum |
| `sim/Physics/PoweredPhysics.cs` | Modify | Report thrust and aero acceleration separately rather than one `ExtraAcceleration`; keep the sum for the coast/handoff checks that use it |
| `sim/Physics/FlightSession.cs` | Modify | Capture the last-applied set in the substep loop, as it already does for gimbal deflection |
| `sim/Presentation/VesselForceSnapshot.cs` | New | One immutable value type: the vectors, their application points, their magnitudes, and the frame they are in |
| `sim/Presentation/RenderFrameSnapshot.cs` | Modify | Carry it per vessel |
| `sim/Presentation/SimPresentationAdapter.cs` | Modify | Populate it; recompute gravity here from position and `mu` |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Expose the captured set for the adapter |
| `unity/Assets/Periapsis/Scripts/ForceVectorOverlay.cs` | New | Arrow GameObjects per vessel per vector, colour, log scale, TMP magnitude labels, key toggle |
| `unity/Assets/Periapsis/Editor/SceneBuilder.cs` | Modify | Register the component on the WorldScene SimHost, beside `FlightHud` / `Navball` |
| `tests/Periapsis.Sim.Tests/ForceSnapshotTests.cs` | New | Sums, frames, separation of drag from lift, and that the reported components reconstruct the totals |
| `docs/09-simulation-core.md` | Modify | Record that per-source force reporting is part of the model's interface |
| `docs/10-presentation-layer.md` | Modify | Record the overlay, its palette, and that a log-scaled arrow is not a measurement |

## Implementation Order

1. **Split the sources.** `VesselAeroSampler` (drag vs lift), `ControlTorque` (three components),
   `PoweredPhysics` (thrust vs aero). Each keeps its existing summed output so no caller changes
   behaviour. Unit-test that the parts still add up to the whole before anything consumes them.
2. **Capture and carry.** `FlightSession` substep capture, session accessor, snapshot type, adapter
   population, gravity recomputed at the adapter.
3. **Draw.** `ForceVectorOverlay`: arrows, colours, log scale, labels, toggle, per-vessel lifecycle.
4. **Register** in `SceneBuilder`.
5. **Docs.**
6. **Tune** the log mapping and arrow head size once on a real launch — expect one pass.

## Verification

**Unit tests**

- The reported components sum to the totals the step already produced, for aero, control torque, and
  acceleration. This is the property that keeps the overlay honest: if the parts do not reconstruct
  the whole, the overlay is showing a fiction.
- Drag and lift are reported separately and are both non-zero for a craft with a lifting surface in
  atmosphere — today they are indistinguishable.
- A vessel with no atmosphere reports zero aero force, not a residue.
- Application points are in the vessel body frame and CoM-relative, matching the convention
  `MomentOfInertia` and `VesselAeroSampler` already use.

**Functional checks in the editor**

| Check | Expected |
|---|---|
| Toggle key on the pad, engine off | gravity arrow only, at CoM, pointing down |
| Throttle up | orange thrust arrow appears at the engine, roughly opposing gravity |
| Pitch input under thrust | yellow gimbal-torque axis arrow appears; thrust arrow visibly tilts |
| Ascent into atmosphere | cyan drag grows with speed and opposes velocity |
| `T` with wheels only | blue torque arrow, no yellow |
| Toggle off | every arrow gone, no leaked GameObjects between vessels or scene loads |

**Regression** — the unchanged-flight check from `docs/plans/023-flight-hud-and-orbital-ops.md`, plus
`dotnet test` green and `unity/sync-plugins.ps1` run.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Splitting `VesselAeroSampler`'s return touches the aero path 021b tuned | Medium | Keep the summed output as the primary result and add the breakdown beside it; assert the parts sum to it |
| Log scaling invites misreading arrow length as force | Medium | Numeric labels are not optional, and the scale legend states the mapping |
| Frame errors (body vs world vs Unity's Y↔Z swap) would draw plausible arrows pointing wrong | **High** | Every vector carries the frame it is in; convert once, at the renderer boundary; test the convention on gravity, whose direction is known independently |
| Arrow GameObject churn per frame | Low | Create once per vessel and reuse, exactly as the CoM/CoT markers do |
| Overlay becomes a maintenance burden as sources change | Low | It reads a snapshot type; a new force source appears as a new field, not new drawing code |
| Key allocation drifts from the 023 census, colliding with a later part's controls | Medium | `F10` is taken from the census's own free list and from the function-key block 023c is already moving the CoM/CoT toggle into; no letter is consumed, and the census in `023` §3 stays the single source of truth |
| Per-part aero forces still invisible (only the aggregate is drawn) | Medium | Named as a Future Enhancement; the aggregate plus its centre of pressure answers most questions |

## Future Enhancements

1. Per-part aero arrows, for diagnosing which fin is doing what.
2. A vector history trail, to see how a departure built up.
3. Magnitudes streamed to a CSV for offline plots.
4. Showing the same vectors in the map view at map scale.
5. Toggling individual vector kinds rather than the whole overlay.

---

## Confirmed defect, 2026-09-04: aero force and torque are never reported (the unrun check would have caught it)

025 shipped with three in-Editor checks unrun, one of them **"drag growing with speed"**. It would have
failed immediately: **no drag or lift is reported at all, at any speed.**

**Location.** `sim/Physics/FlightSession.cs`. `lastDragForceBodyFrame`, `lastDragTorqueBodyFrame`,
`lastLiftForceBodyFrame` and `lastLiftTorqueBodyFrame` are declared (~640–643) and assigned
`Vec3.Zero` (~750–753) — and **never assigned anything else.** The comment beside them says the
breakdown "would be recalculated from VesselAeroSampler, but the computation is expensive… Leave zero
here; the adapter builds the full snapshot", and the adapter does not do so either.

**Consequences.** Every consumer is told aero is zero:
`DemoFreePlaySession.BuildForceSnapshot` derives `DragApplicationPointBodyFrame` /
`LiftApplicationPointBodyFrame` from those zeros via `ComputeApplicationPoint`, so the 025 overlay
draws **no drag or lift arrow ever**, and any diagnostic reading the snapshot sees an aero-free
flight.

**The physics is unaffected** — aero *is* applied. Measured on a pod + FL-T100 + LV-T45 launched
straight up at TWR 2.4, SAS on, no stick input, from `flight-log.csv`: with the snapshot reporting
`dragN = liftN = 0.000` for all 2,319 frames, the aero pitch moment inferred as
`I·alpha − controlTorque` grows exactly with dynamic pressure —

| surface speed | inferred aero pitch moment |
|---|---|
| 18 m/s | 97 N·m |
| 55 m/s | 908 N·m |
| 91 m/s | 2,603 N·m |
| 125 m/s | 4,856 N·m |
| 142 m/s | 6,043 N·m |
| 158 m/s | **7,046 N·m** |

— while control torque mirrors it almost exactly (net `I·alpha` under 15 N·m for most of the run),
saturating at 6,923 N·m (wheels 5,000 + gimbal 1,923 at 31 % throttle). At ~158 m/s the aero moment
overtakes available authority and the craft departs.

**Why this matters beyond the missing arrows.** It makes aerodynamic behaviour undiagnosable from
inside the game: the one number that would say whether that 7,046 N·m is right — the drag force and
its application point — is the number being zeroed. Whether our aero moment is *correct* is still
open (an implied centre-of-pressure arm of roughly 1.5 m on a ~3.3 m rocket looks too long), and it
cannot be settled until this is fixed.

**Not a snapshot-only fix.** The values have to come from the same `VesselAeroSampler` pass the
physics already runs, or the reported figure will be a second, independently-computed number that can
disagree with the applied one — which is the failure mode 025's own Risk table warns about.
