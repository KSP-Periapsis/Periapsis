# 024-engine-gimbal-thrust-vectoring.md — Engine gimbal steers the craft, and stability assist uses it

**Status: implemented.** Gimbal is the *first* torque source, ahead of reaction wheels and RCS; the deflection rotates the thrust vector (axial `cos θ` loss and lateral component included) and the renderer draws the angle the physics used. Roll excluded on the evidence in `docs/18` §5.1.
**Corrected 2026-09-03:** this line read "a third torque source between reaction wheels and RCS", which is the order 024 shipped and which made the gimbal unreachable in practice rather than merely second — a Mk1 pod's 5 kN.m of wheel authority absorbed the whole ~1.7 kN.m demand of a small launcher, so the nozzle never moved however hard the stick was pushed. Two further defects in the shipped work were found later and fixed in `01ae2ce`: the lever arms were built in the assembly frame rather than the vessel body frame, making yaw authority exactly zero for every centreline engine, and the deflection was derived from a magnitude so both stick directions tilted the nozzle the same way. Separately, `026` records that the controller's gains cap angular acceleration at a flat 0.125 rad/s^2 whatever the craft's capacity, which limited the gimbal along with everything else.
**Deferred, deliberately:** deflection is applied immediately — the `gimbalResponseSpeed` slew is not implemented (that field exists only on newer parts, so most stock engines have no slew rate to apply), and `docs/09` records it as not implemented rather than as done.
**Verification still open:** the plan's in-editor functional checks have not been run; the sim side is covered by `GimbalAuthorityTests`, `GimbalThrustRotationTests`, `GimbalMountBuildTests` and `GimbalEndToEndTests`.
**Created:** 2026-09-02
**Depends on:** 020/021d (attitude dynamics, reaction wheels and RCS torque), 018/`docs/18` (`ModuleGimbal` part data)

## Goal

With the engine running, deflecting the nozzle actually turns the craft. Pitch and yaw input tilt
the thrust vector and the vessel rotates because of it, and stability assist (`T`) spends that
thrust vectoring alongside the reaction wheels and RCS to hold the craft steady. A stock launch
becomes controllable in the first kilometre — where fins have no airspeed to work with and a pod's
wheels are far weaker than the engine's own authority — and the nozzle deflection the player can
see on screen is the deflection the physics used.

## Problem

**Observed symptom.** Stability assist feels wrong on a powered ascent: the craft does not hold
steady the way the visible hardware suggests it should. The nozzle swings when steering input is
applied, and nothing follows from it.

**Root cause — two independent facts that happen to look like one bug.**

1. *The physics has no gimbal at all.* `sim/Physics/PoweredPhysics.cs` states the assumption in
   its own doc comment: thrust direction comes from the attitude's body +Z, "an un-gimballed-engine
   assumption". The force is applied at the centre of mass, so it produces exactly zero torque in
   any direction. Control torque comes from `FlightControls.ControlTorque`, whose only sources are
   reaction wheels (free, capacity-limited) and RCS (propellant-draining). Engine thrust is not a
   term in it.

2. *The renderer invents a deflection the sim never computed.*
   `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` (`ApplyGimbalAnimation`, ~line 837) reads
   `session.CurrentControls`, normalises `PitchRate`/`YawRate` against a local
   `ReferenceMaxRate = 0.15` constant, multiplies by the part's parsed `gimbalRange`, smooths it,
   and rotates the gimbal transform. Presentation-only, with no sim counterpart.

**Why this matters.** The two together are worse than either alone. A player watching the nozzle
track their input reasonably concludes the vectoring is modelled and that the vessel's failure to
respond is a physics defect — the exact report that opened this plan. Beyond the mismatch, the
missing authority is large: on a stock pod-and-tank stack the engine's vectoring authority
outweighs the command pod's reaction wheels by a wide margin at full throttle, so the ascent phase
is under-controlled precisely where the player expects the most control.

| | Today | After |
|---|---|---|
| Torque sources | wheels, RCS | wheels, gimbal (while firing), RCS |
| Thrust direction | attitude +Z, always | attitude +Z rotated by the live deflection |
| Nozzle on screen | invented from raw input | the deflection the physics applied |
| Authority at throttle 0 | unchanged | unchanged — gimbal contributes nothing |

## Solution

**Model gimballed engines as mounts, the way RCS is already modelled.** At spawn, join the
vessel's assembly parts against the part catalogue's `ModuleGimbal` data and produce a list of
mounts, each carrying its centre-of-mass-relative position, its share of the craft's thrust, and
its cone half-angle. `DemoFreePlaySession.BuildRcsThrusters` already does exactly this shape of
join for RCS (`part.LocalPose.Position - centreOfMass`) and is the pattern to follow, including its
"parts with no module are skipped, a craft with none gets no authority" behaviour.

**Extend the torque blend from two sources to three, in a stated order.** Reaction wheels first
because they are free and have no side effect. Gimbal second: also free in propellant terms, but
available only while the engine is firing, scaling with throttle, and costing a little axial thrust.
RCS last because it burns monopropellant. This continues the blending policy `ControlTorque`
already documents and `docs/09-simulation-core.md` already records, rather than inventing a second
policy alongside it.

**Available gimbal torque per axis** is, for each mount, its thrust share × throttle × its lever
arm × the sine of its cone half-angle, summed across mounts — the same idealisation the codebase
already accepts for RCS (`thrust × perpendicular distance`, an upper bound because real nozzle
directions live in the `.mu` transforms, not the `.cfg`). Pitch and yaw only.

**Roll is deliberately excluded, on evidence rather than for convenience.**
`docs/18-engine-part-data.md` §5.1 records that `gimbalRange` is a single uniform cone on every one
of the 36 active blocks in the corpus — no per-axis keys, no `gimbalLock`, nothing that describes
roll authority. A centreline engine's deflection cannot produce roll torque anyway. Off-axis engine
clusters could, but nothing in the part data says whether the original permits it, so inventing it
would be a guess dressed as a feature. Note it as future work.

**The deflection is a rotation of the thrust vector, not a free torque.** The step must apply the
rotated force — axial component `cos θ`, lateral component `sin θ` — *and* the torque that arm
produces. Taking the torque while leaving the thrust pointing straight would create angular
momentum out of nothing and would silently make the gimbal a better reaction wheel rather than a
thrust vector. The `cos θ` axial loss and the small lateral translation are the honest price of
steering with the engine, and they are what makes vectoring a trade rather than free authority.

**Deflection is state, slewed toward the demand, not an instantaneous jump.** Parts that declare
`gimbalResponseSpeed` (newer parts only, per docs/18 §5.1) slew at that rate; parts without it
reach the demanded angle immediately.
**Not implemented, 2026-09-02.** The slew was cut during implementation: threading a deflection
state through `AdvancePowered` is invasive, and since `gimbalResponseSpeed` occurs only on newer
parts, most stock engines would reach the angle at once regardless — so the cost bought a minority
of parts a polish detail. Deflection is applied immediately. The paragraph stays as written because
it is still the intended design; `docs/09` and the task doc both record it as not implemented rather
than as done, and a dead field left behind by the first attempt (with a doc comment claiming it was
slewed) was removed rather than left to imply otherwise. Hold one aggregate deflection for the vessel rather than one
per part: per-nozzle firing geometry is not resolvable from `.cfg` data (docs/18 §5.2 corrects an
earlier assumption here — the gimbal transform and the thrust transform are *different* objects on
28 of the 35 engines that declare both), so a per-part state would carry precision the data cannot
justify.

**Recompute thrust direction inside the substep loop.** `FlightSession.AdvancePowered` recomputes
`ControlTorque` per substep, on purpose, because the rate error shrinks as the vessel spins up — but
`thrustDirectionOverride` is computed once per frame by `DemoFreePlaySession.StepPowered` and goes
stale across those substeps. That staleness is invisible today; with the gimbal in the loop it
becomes a visible lag between deflection and response. Thrust direction should be derived per
substep from the substep's attitude and deflection, with the caller-supplied override kept as the
un-gimballed fallback it already is.

**The renderer stops guessing.** `ApplyGimbalAnimation` should consume the deflection the sim
actually used, carried on the render snapshot, and drop its `ReferenceMaxRate` normalisation and
its private smoothing (the sim now owns the slew). Keep Block 14's compose-onto-rest-pose fix
exactly as it is. Per docs/18 §5.2, do not assume rotating the gimbal transform moves the thrust
origin — the physics does not depend on the visual hierarchy either way.

**Scope boundary — this plan does not change the control law.** Stability assist stays
rate-nulling: it damps rotation, it does not return the craft to a heading it has drifted off.
Giving SAS an attitude-error term is a different feature and it is already scoped — the umbrella
`docs/plans/023-flight-hud-and-orbital-ops.md` lists **023b** as "Hold targets (current,
prograde/retro, normal, radial, target, anti-target)", and "hold current" *is* attitude hold. This
plan makes 023b markedly more effective by giving it thrust to work with; it must not absorb it.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Parts/EnginePartData.cs` | Modify | Add a by-part-name gimbal build alongside the existing `TryParseGimbal`, mirroring `RcsData.BuildByPartName` / `ReactionWheelData.BuildByPartName`. `GimbalSpec` already lives here |
| `sim/Physics/FlightControls.cs` | Modify | Gimbal mount type; gimbal capacity in `ControlTorque` between wheels and RCS; result carries the deflection actually commanded |
| `sim/Physics/FlightSession.cs` | Modify | Thread mounts + throttle into the substep loop; slew the deflection state; derive thrust direction per substep from attitude + deflection |
| `sim/Physics/PoweredPhysics.cs` | Modify | Accept the deflected thrust direction; retire the "un-gimballed-engine assumption" wording it now contradicts |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Hold the catalogue gimbal map; build mounts from assembly parts + CoM; pass them and the throttle through; expose current deflection |
| `sim/Presentation/RenderFrameSnapshot.cs` | Modify | Carry the deflection (and which parts gimbal) to the renderer |
| `sim/Presentation/SimPresentationAdapter.cs` | Modify | Populate the new snapshot fields |
| `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` | Modify | Drive `ApplyGimbalAnimation` from the snapshot; delete the invented normalisation and smoothing |
| `tests/Periapsis.Sim.Tests/GimbalAuthorityTests.cs` | New | Capacity, blend order, momentum consistency, throttle gating, no-gimbal craft |
| `tests/Periapsis.Sim.Tests/GimbalMountBuildTests.cs` | New | Catalogue join: cone, arm, thrust share, commented-out block, twin-nozzle part |
| `docs/09-simulation-core.md` | Modify | Extend the blending-policy and stability-assist paragraphs (§ around line 380) to three sources |
| `docs/10-presentation-layer.md` | Modify | Record that the nozzle deflection is sim state the renderer reads, not a presentation animation |

## Implementation Order

1. **Data join.** By-part-name gimbal map in `EnginePartData`, honouring docs/18 §5.3 (a
   commented-out `ModuleGimbal` block must not count) and §5.1 (a part may carry two blocks).
2. **Mount build.** Session-side join of assembly parts + CoM + thrust shares into mounts,
   mirroring `BuildRcsThrusters`. Unit-testable without any physics.
3. **Authority.** Gimbal capacity inside `ControlTorque`, between wheels and RCS; the result
   reports the deflection that capacity implies. Still nothing applied to motion.
4. **Force and torque.** Slew the deflection in the substep loop; rotate the thrust vector; apply
   the rotated force and its torque. This is the step where momentum consistency must be checked.
5. **Snapshot + renderer.** Carry the deflection out and make the animation follow it.
6. **Docs.** `09` and `10`, at the paragraphs named above.
7. **Tune.** One pass on cone slew feel and on whether wheels-before-gimbal produces visible
   two-stage response; expect a small constant, not a redesign.

## Verification

**Unit tests**

- A single centreline engine with a 1° cone and a 10 m arm produces the expected pitch capacity,
  and zero roll capacity.
- Capacity is zero at throttle 0 and scales linearly with throttle.
- A craft whose engines declare no `ModuleGimbal` gets exactly zero gimbal torque (and the wheels
  behave as they do today — the regression that matters most).
- Blend order: with wheels able to meet the whole demand, gimbal deflection stays zero and no RCS
  propellant is drawn; with wheels saturated and the engine firing, the shortfall goes to the
  gimbal before RCS.
- Momentum consistency: deflecting produces both the torque *and* the lateral force; total axial
  thrust falls by `cos θ`.
- The commented-out `ModuleGimbal` part (docs/18 §5.3 names it) yields no mount; the twin-nozzle
  part yields the mounts its two blocks describe.

**Functional checks in the editor**

| Check | Expected |
|---|---|
| Throttle up on the pad, pitch input | craft rotates under thrust; nozzle deflection matches the direction it rotates |
| Same input at throttle 0 | nozzle stays neutral, craft responds only as far as wheels/RCS allow |
| `T` during a gravity turn | craft damps oscillation noticeably faster with the engine lit than with it shut |
| Full-throttle ascent, no input | no phantom yaw or roll drift from the new lateral force term |
| Craft with no gimballed engine | ascent behaves exactly as before this plan |

**Regression** — the umbrella's unchanged-flight check (`023` line 161): pad spawn, gravity turn,
`T`/`R` toggles, warp, staging, `V`/`M`, hub → build → launch → return. Plus `dotnet test` green
and `unity/sync-plugins.ps1` run, since this touches `sim/`.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Thrust is one lumped `SimpleThruster` built from the **first** engine part found (`DemoEngineModule.TryCreateStockThruster`), so a multi-engine craft already flies on one engine's thrust | Medium | Pre-existing and out of scope. Apportion mount thrust *shares* out of that same total so force and torque stay mutually consistent whatever the total is. Do not silently fix TWR here — it would move every craft's performance and is its own plan |
| Lateral thrust component introduces translation the player did not ask for | Medium | It is physically correct and small at stock cone angles; verify no drift accumulates at zero input, which would indicate a sign error rather than physics |
| Wheels-then-gimbal ordering could feel like two-stage response | Low | Deliberate and documented; tune in step 7 only if visible |
| Gimbal makes aerodynamic departure harder to provoke, weakening 021's deliberate "a flip must be able to build" property | Medium | Authority is gated on throttle, so cutting the engine restores the old behaviour exactly; keep a test that a craft with the engine shut still departs |
| Renderer and sim disagree during the slew | Low | Single source of truth: the renderer reads sim state and keeps no angle of its own |
| Per-nozzle direction is still idealised | Low | Same accepted limitation as RCS, recorded in `docs/09`; upper bound on real authority |

## Future Enhancements

1. Roll authority from off-axis engine clusters, if part data or behavioural observation ever
   justifies it (docs/18 §5.1 currently does not).
2. Per-engine propulsion: real total thrust, per-engine throttle and flameout, replacing the single
   lumped thruster.
3. Per-nozzle thrust directions read from `.mu` transforms, for both RCS and gimbal (already named
   as future work by 021d).
4. `gimbalLimit` / player-facing gimbal lock, if a use case appears.
5. A HUD indication of gimbal saturation, once 023a's HUD is settled.
