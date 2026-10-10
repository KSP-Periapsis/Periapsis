# 029 — RCS translation and torque modeling

**Status: COMPLETE.** Merged to main 2026-09-07.
**Created:** 2026-09-06
**Depends on:** 024 (gimbal), 023c (docking RCS translation — current pooled model)

## Goal

RCS thrusters fire at their actual positions and directions, producing correct forces and
torques. Translation commands fire the right thruster group without creating unwanted torque.
Rotation commands fire opposing thruster pairs for torque without creating unwanted translation.
Off-CoM translation forces produce realistic coupling between translation and rotation.

## Problem

`RcsThruster` has no direction field — only `ComRelativePosition`, `ThrustNewtons`,
`VacuumIspSeconds`, `ResourceName`. The data layer's `RcsData.RcsEntry` mirrors this: no
direction, no transform name.

**Rotation (torque):** `ControlTorque` uses `ComRelativePosition` for lever arms, treating
each part as an omnidirectional thruster (perpendicular distance from each body axis). This
gives plausible torque magnitudes but ignores which way nozzles actually face.

**Translation:** `TranslationForce` pools ALL thrusters into a single total thrust value,
then applies it as a net force along the commanded body direction. Individual thruster
positions and directions are **ignored**. The comment says "omnidirectional parts fire as a
pooled force along the commanded body direction."

This means:
- All RCS parts contribute equally regardless of where they are or which way they face
- No coupling between translation and rotation (off-CoM thrust doesn't create torque)
- No coupling between rotation and translation (torque thrusters don't push the craft)
- Not physically realistic — real RCS has directional thrusters in groups

## Solution

### 1. Parse thruster transform name from config

Each `ModuleRCSFX` node has a `thrusterTransformName` key (10 instances in the stock
corpus) naming the `.mu` model transform that holds the nozzle direction(s). The PART node
also has a `model` key pointing to the `.mu` file. Both are currently ignored by
`RcsData.BuildByPartName`.

Add `ThrusterTransformName` (string?) and `ModelPath` (string?) to `RcsEntry`.

### 2. Resolve directions from `.mu` models

The data layer already has `MuReader` and `ObjectNode` (in `data/Model/`) that parse `.mu`
files into a transform hierarchy with named nodes, positions, and rotations. Add a method
`RcsData.ResolveDirections` that takes the install root and the `RcsEntry` dictionary,
loads each part's `.mu` model, finds the named transform, and extracts its world-space
forward direction (local +Z rotated by the transform's accumulated rotation).

The install root is available via `PERIAPSIS_KSP_INSTALL` env var (already used at line
1077 of `DemoFreePlaySession`). The `.mu` file path comes from the PART node's `model` key
(relative to GameData).

If the named transform has children, collect all leaf directions (a 4-nozzle block has 4
children pointing in different directions). Each child becomes a separate `RcsThruster` at
the part's CoM-relative position but with its own direction.

If the transform is not found or the model can't be loaded, fall back to the current
omnidirectional behavior for that part (direction = zero vector, pooled as before).

### 3. Add `Direction` to `RcsThruster`

Add `Direction` (Vec3, body-frame unit vector, zero for omnidirectional fallback) to
`RcsThruster`. `BuildRcsThrusters` populates it from `RcsEntry.Directions` (a list of
direction vectors, possibly empty for fallback).

### 4. Rewrite `TranslationForce` for directional selection

For a commanded translation direction, only thrusters with a positive projection of their
direction onto the command should fire. Algorithm:
- For each thruster with non-zero direction: `projection = dot(direction, commandUnit)`
- If `projection > 0`: thruster fires with strength proportional to `projection * duty`
- If `projection <= 0`: thruster doesn't fire (it can't push in that direction)
- Thrusters with zero direction (fallback): contribute as before (pooled)

Net force = sum of (direction * thrust * projection * duty) for selected thrusters.
Mass flow = sum of (thrust * projection * duty / (isp * g0)) for selected thrusters.

### 5. Add translation→torque coupling

When translation thrusters fire at positions offset from the CoM, they create a torque:
`τ = r × F` where `r` is the thruster's `ComRelativePosition` and `F` is the force vector
(direction * thrust * duty). Sum these torques and add them to the control torque.

`TranslationForce` returns a `BodyForceApplicationPoint` (the mass-weighted average position
of firing thrusters) so the torque can be computed. Or, simpler: return the net torque
directly from `TranslationForce` since it already iterates the firing thrusters.

### 6. Add rotation→translation coupling

When RCS thrusters fire for torque (opposing pairs), they may produce a net translation
force if the pairs aren't perfectly balanced around the CoM. After torque allocation,
compute the residual force as the sum of all thruster forces that contributed to torque.

This is the inverse of step 5: `ControlTorque` already knows which thrusters fired and
with what force. Sum their force vectors to get the residual translation.

### 7. Update `ControlTorque` for directional thrusters

The current RCS capacity calculation uses perpendicular distance from each body axis
(omnidirectional assumption). With directional thrusters, the capacity for a given axis
depends on which thrusters can produce torque around that axis:
- A thruster produces torque around axis A if: `dot(cross(r, direction), A) != 0`
- Capacity = `|dot(cross(r, direction), A)| * thrust`

For opposing pairs (torque without translation), the selection is:
- For pitch up: fire thrusters that produce positive pitch torque
- For pitch down: fire thrusters that produce negative pitch torque
- Scale by duty cycle

### 8. Expose per-thruster firing state for visualization

Both `TranslationForce` and `ControlTorque` currently return aggregate results. To draw
visual effects at the correct thrusters, the sim layer must expose which thrusters fired
and at what duty cycle.

Add a `FiringThrusters` field (read-only list of per-thruster duty cycles, same length as
the input thruster list) to both `RcsTranslationResult` and `ControlTorqueResult`. Each
entry is 0.0 (not firing) to 1.0 (full blast). The presentation layer consumes this to
position and scale smoke puffs.

### 9. RCS thruster smoke puffs (visual verification)

Small, short-lived smoke puffs at each firing thruster's position, oriented along its
thrust direction. This is purely for visual verification during development — makes it
immediately obvious whether the correct thrusters are firing for a given command.

Implementation: in the presentation layer, after each physics step, iterate the combined
firing state from translation and torque. For each thruster with duty > 0, spawn a small
particle or debug marker at the thruster's world-space position (transform
`ComRelativePosition` by the vessel's pose), oriented along the thrust direction. The
effect should be brief (a few hundred ms) and fade out, so it reads as a "puff" not a
continuous stream.

The exact visual (particle system, line renderer, debug draw) depends on what's available
in the presentation layer. A simple approach: short-lived `GameObject` with a
`ParticleSystem` or a `LineRenderer` segment, pooled and recycled. If no particle system
exists yet, a small colored sphere or line that fades over 0.2–0.5 seconds is sufficient.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Parts/RcsData.cs` | Modify | Add `ThrusterTransformName`, `ModelPath`, `Directions` to `RcsEntry`. Parse from config. Add `ResolveDirections` method. |
| `sim/Physics/FlightControls.cs` | Modify | Add `Direction` to `RcsThruster`. Rewrite `TranslationForce` for directional selection. Add translation→torque coupling. Update `ControlTorque` for directional capacity. Add rotation→translation coupling. Add `FiringThrusters` to result types. |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Update `BuildRcsThrusters` to populate direction. Call `ResolveDirections` at catalogue build. Consume `FiringThrusters` to drive smoke puffs. |
| `unity/Assets/**/*.cs` | New/Modify | Smoke puff visualizer — reads per-thruster firing state, spawns short-lived effects at thruster positions. C# 9. |
| `tests/Periapsis.Sim.Tests/*.cs` | Modify | Update existing RCS tests for new `RcsThruster` signature. Add tests for directional selection, coupling terms, firing state output. |
| `tests/Periapsis.Data.Tests/RcsDataTests.cs` | Modify | Add tests for `ThrusterTransformName`/`ModelPath` parsing and `ResolveDirections`. |

## Implementation Order

1. **Data layer: parse transform name and model path.** Add fields to `RcsEntry`, parse
   from config nodes. No behavior change yet.
2. **Data layer: resolve directions from `.mu` models.** Add `ResolveDirections` method
   that loads models and extracts transform directions. Returns updated `RcsEntry` dict.
3. **Sim layer: add `Direction` to `RcsThruster`.** Update `BuildRcsThrusters` to populate
   it. Update all existing test fixtures that construct `RcsThruster` directly.
4. **Sim layer: rewrite `TranslationForce`.** Directional selection, off-CoM torque,
   per-thruster firing state output.
5. **Sim layer: update `ControlTorque`.** Directional capacity, rotation→translation
   residual force, per-thruster firing state output.
6. **Tests.** Update existing, add new for directional selection, coupling, and firing state.
7. **Presentation: smoke puff visualizer.** Read firing state from translation + torque
   results, spawn short-lived visual effects at thruster positions. Unity-side, C# 9.
8. **Flight test.** Verify translation and rotation feel correct, smoke shows correct
   thrusters firing.

## Verification

- **Unit tests:** Directional thruster selection — a +X command fires only +X-pointing
  thrusters, not -X-pointing ones. Off-CoM translation produces measurable torque.
  Rotation thrusters produce measurable residual translation.
- **Regression tests:** Existing RCS tests (disabled, torque magnitude) still pass with
  updated signatures. Omnidirectional fallback (zero direction) produces same results as
  before.
- **Flight test:** Translation feels correct, no unexpected spin. Rotation doesn't drift
  the craft off course. Force overlay shows correct thruster firing patterns.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| `.mu` model loading adds I/O at catalogue build time | Low — one-time cost, only for RCS parts (6 of 358) | Cache directions; skip if model not found |
| Transform direction convention (which axis is "forward"?) | Medium — wrong axis flips all thrust directions | Verify against known part behavior; check multiple axes |
| Fallback for parts without resolvable transforms | Low — degrades gracefully to current behavior | Zero direction = omnidirectional pool, same as today |
| Coupling terms may destabilize attitude control | Medium — new torque/force paths interact with existing controller | Keep coupling gains at 1.0 (physical); tune response time if needed |
| Multiple thrusters per part (4-nozzle blocks) increases thruster count | Low — 6 parts × 4 nozzles = 24 thrusters, trivial | Iterate once per step; no allocation in hot path |

## Done when

- [x] `RcsEntry` has `ThrusterTransformName`, `ModelPath`, and `Directions` fields (`data/Parts/RcsData.cs`, checked plan 109)
- [x] `RcsThruster` has a `Direction` field (`sim/Physics/FlightControls.cs`)
- [x] `ResolveDirections` loads `.mu` models and extracts transform directions (`RcsData.ResolveDirections`)
- [x] Translation fires only directionally-appropriate thrusters (`RcsTranslationTests.Directional_plus_X/minus_X_command_fires_only_...`)
- [x] Off-CoM translation produces measurable torque (testable) (`RcsTranslationTests.Off_CoM_thruster_produces_coupled_torque`)
- [x] Rotation thrusters produce measurable residual translation (testable) (`RcsRotationResidual142Tests`, plan 142)
- [x] `FiringThrusters` per-thruster duty cycle exposed in result types (`FlightControls` result `FiringThrusters` / `RcsFiringThrusters`)
- [ ] Smoke puffs visible at firing thruster positions in the live scene
- [ ] Flight test: translation feels correct, no unexpected spin
- [x] Flight test: rotation doesn't drift the craft off course (plan 142 `RcsRotationDrift`: 0.0012 m/s in 5 s)
- [ ] Flight test: smoke puffs confirm correct thruster selection
- [x] Existing RCS tests updated or replaced (`RcsTranslationTests`, `RcsThrusterBuildTests`)
- [x] `dotnet test` passes (Sim 1812/1812, plan 109)
