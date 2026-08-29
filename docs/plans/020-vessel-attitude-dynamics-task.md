# 020-vessel-attitude-dynamics-task.md — Implementation task

Read `docs/plans/020-vessel-attitude-dynamics.md` for full architectural context before starting.
This task doc assumes you've read it. Implement all blocks below. Follow existing conventions
strictly (readonly record structs for value types, static classes for pure functions, XML doc
comments, `Guard.ThrowIfNull`). **Stop before committing.**

Reminder from `CLAUDE.md`: this is Activity A's implementation phase (clean-room engine). Do not
read `unity-merged/`, `decompiled/`, or `RECONSTRUCTION-NOTES.md`.

This plan depends on `docs/plans/019-atmosphere-and-drag.md`'s work (`sim/Aero/DragCubeSampler.cs`,
`LiftingSurfaceSampler.cs`, `StockAtmosphere.cs`, `AtmosphereSource.cs`, `data/Physics/
PhysicsConfig.cs`) — confirm it's present in the working tree before starting (branch
`atmosphere-drag-lift` at time of writing; check with the user if unsure whether it's merged yet).

Background reading before you start:
- `sim/Physics/PhysicsState.cs`, `FlightControls.cs` — current point-mass state and the kinematic
  attitude type whose role is changing.
- `sim/Craft/CraftAssembly.cs` — `CraftAssemblyPart`, `ComputeCom`, `CentreOfMass`.
- `sim/World/World.cs` — `RebaseParts` (the existing "re-origin a part list" pattern, currently
  keyed to first-part, docking-split-only).
- `sim/Presentation/SimPresentationAdapter.cs`, `RenderFrameSnapshot.cs` — how render snapshots are
  built and consumed by `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` (read enough of the
  Unity script to confirm it only consumes `VesselBodyLocalPosition/Rotation` verbatim and needs no
  changes — do not edit anything under `unity/Assets` unless you find this assumption wrong).
- `sim/Aero/DragCubeSampler.cs`, `LiftingSurfaceSampler.cs`, `data/Physics/PhysicsConfig.cs` — the
  per-part evaluators this plan aggregates, and where `angularDragMultiplier` comes from.
- `sim/Physics/PhysicsIntegrator.cs`, `PoweredPhysics.cs`, `FlightSession.cs` — the existing
  translational step loop this plan adds a parallel rotational step to.
- `sim/Math/Quat.cs`, `Vec3.cs` — available operations (`Rotate`, `FromAxisAngle`, `Conjugate`/
  `Inverse`, `Cross`) for composing/inverting rotations and computing lever-arm torques.

## Implementation blocks

### Block 1 — Centre-of-mass–relative rendering

- Add a CoM-rebase method to `sim/Craft/CraftAssembly.cs` (alongside `ComputeCom`): given the
  existing `CentreOfMass` and the part list, produce a new part list (or an offset to apply) with
  every `LocalPose.Position` expressed relative to `CentreOfMass` instead of the craft file's own
  origin. Mirror `World.RebaseParts`'s subtraction approach, but keyed to `CentreOfMass`, not "first
  part," and applied unconditionally (not just on the docking-split path).
- Update `sim/Presentation/SimPresentationAdapter.cs` wherever it builds `RenderVesselSnapshot`
  from `WorldVessel.AssemblyParts` to use the CoM-rebased poses instead of the raw craft-frame ones,
  so the presentation root (what Unity actually rotates) sits at CoM.
- Do **not** change `World.RebaseParts`'s existing first-part behaviour for the docking-split path
  unless you find it's actually the same code path as the render path (check before assuming).

**Test:** a hand-built multi-part craft with an asymmetric mass distribution — confirm the CoM-
rebased part positions are correct (each part's position minus the known CentreOfMass), and that
the render snapshot's positions reflect this.

### Block 2 — `AttitudeState` and `MomentOfInertia`

- `sim/Physics/AttitudeState.cs`: `readonly record struct AttitudeState(Quat Orientation, Vec3
  AngularVelocity)`. Pick body-frame or world-frame for `AngularVelocity` and document the choice
  in the type's own doc comment (whichever is more consistent with how `Quat.Rotate`/
  `FromAxisAngle` are already used elsewhere in this codebase — check `FlightControls.cs` for the
  existing convention). Add an `Integrate(AttitudeState, netTorque, momentOfInertia, deltaTime)` (or
  similar) static method: `AngularVelocity += (netTorque / momentOfInertia) * deltaTime` (component-
  wise if `momentOfInertia` is a scalar, which it is per Block 3), then `Orientation` advances by
  the standard quaternion derivative from `AngularVelocity * deltaTime`, normalized after.
- `sim/Physics/MomentOfInertia.cs` (or a static method wherever fits best): given a
  `CraftAssembly`/part list and its `CentreOfMass`, compute `I = Σ mᵢ · |rᵢ − CoM|²` (scalar, point-
  mass approximation — do not attempt a full tensor). Document this as a deliberate simplification
  in the type's own doc comment, per the plan.

**Test:** hand-built craft with known part masses/positions — confirm `I` matches an independently
worked-out value. `AttitudeState.Integrate` against a known constant torque (checked against the
analytic angular-velocity-vs-time formula) and against zero torque (orientation unchanged).

### Block 3 — `VesselAeroSampler`

`sim/Aero/VesselAeroSampler.cs`: given a vessel's attitude (`AttitudeState.Orientation`), its
velocity relative to the local atmosphere, its `CraftAssembly` (CoM-relative part poses from
Block 1), a `PartDragCubes` lookup (`data/Parts/DragCubeSet.cs`, `019`) and `PhysicsConfig`
(`019`), a method that:
1. For each part with a known drag cube (by matching its part name/`url` — check how
   `DragCubeSet`/`PartDragCubes` keys parts and how `CraftAssemblyPart.PartName` maps to that key;
   parts without a match contribute nothing, not an error):
   - Transform the vessel's velocity-relative-to-atmosphere into the part's own frame: compose
     `Orientation` with the part's `LocalPose.Rotation` (check `Quat` multiplication order against
     existing usage, e.g. `FlightControls.Attitude.Rotate(...)`, to get this right — a swapped
     order silently produces a plausible-looking but wrong rotation).
   - Call `DragCubeSampler`'s evaluator (whatever variant/label — for v1, use `Default` if present,
     documented as a simplification; module-state-to-label mapping is `019`'s own open question,
     not this plan's to solve).
   - Transform the returned force/torque back to the vessel frame (inverse of the same rotation).
   - Accumulate net force, and net torque about CoM: `torque += Cross(partPosition − CoM, force) +
     cubeTorque`.
2. Do the same for parts carrying a `ModuleLiftingSurface`-equivalent against
   `LiftingSurfaceSampler` (check how a part is identified as a lifting surface in this codebase —
   grep `PartDefinition.cs`/`data/Parts/` for any existing module-tag field; if none exists yet,
   document this as skipped for v1 rather than inventing a heuristic).
3. Return `(NetForce: Vec3, NetTorque: Vec3)`.

**Test:** hand-built two-part fixture (one drag-cube-bearing part fore of CoM, one aft, distinct
areas) — confirm net torque direction matches which side has more drag, and that a symmetric
fixture (equal drag fore and aft) nets to zero torque.

### Block 4 — Wire into the step loop

- `sim/Physics/FlightControls.cs`: change `PitchRate`/`YawRate`/`RollRate`'s role from "directly
  rotate `Attitude`" to "commanded rate the control system tries to achieve" — add a method (e.g.
  `ControlTorque(FlightControls, AttitudeState, gain)`) that returns a torque proportional to
  `(commandedRate − currentAngularVelocity)` (a simple proportional controller — do not build a
  full PID or real RCS/gimbal model, per the plan's explicit scope). **Grep the whole repo for
  every `FlightControls.Attitude`/`FlightControls.Integrate` usage** (the plan flags this as a real
  risk) and update each call site to use `AttitudeState.Orientation` as the source of truth instead.
- `sim/Physics/PhysicsIntegrator.cs`: add an attitude-aware step (parallel to the existing
  `StepWithAero`) that advances `AttitudeState` using `VesselAeroSampler`'s net torque plus
  `ControlTorque`, damped by `angularDragMultiplier` (`PhysicsConfig`). Keep the existing
  translational-only `Step`/`StepWithAero` working unchanged for callers that don't pass an
  `AttitudeState` — this must be additive.
- `sim/Physics/PoweredPhysics.cs`: **resolve the double-counting question explicitly** — when
  attitude dynamics (and therefore `VesselAeroSampler`'s per-part force) are active for a vessel,
  do not also apply `019`'s flat `AeroProfile`/`DragForce.Acceleration` path for the same vessel;
  document which path is authoritative when. Thread `AttitudeState` through `Step`/`StepCoast`/etc.
  Optionally: when no `thrustDirectionOverride` is given and `AttitudeState` is present, derive
  thrust direction from `AttitudeState.Orientation` (un-gimballed engine assumption) — keep the
  override parameter working for callers that don't use attitude.
- `sim/Physics/FlightSession.cs`: thread `AttitudeState` through the session's step API the same
  way `PhysicsState` already is.

**Test:** every pre-existing test in `tests/Periapsis.Sim.Tests/` that doesn't pass an
`AttitudeState` must keep passing unchanged (attitude dynamics off/absent ⇒ old behaviour). Add a
new integration test: a stable-vs-unstable craft pair (per the plan's Verification section) flown
through a real Kerbin ascent profile using `019`'s real atmosphere, confirming the stable craft's
`AngularVelocity` stays bounded and the unstable one's grows and its orientation departs from
prograde.

### Block 5 — `tools/Headless` wiring

Add a flag to fly with attitude dynamics enabled (fit naming/argument conventions to the existing
file — check how `--atmosphere`/other flags are structured). Print `AttitudeState.Orientation`
(e.g. as pitch/yaw/roll or a forward vector) and `AngularVelocity` magnitude as telemetry, the way
other physics state is already printed. Do a rough performance check on a realistically-sized craft
(check `tests/Periapsis.Sim.Tests/` or the vessel editor for what "realistic part count" means in
this project's own fixtures) and report the per-step cost of `VesselAeroSampler` — not a full
optimization pass, just confirm it isn't pathological, per the plan's risk table.

## Acceptance criteria

- [ ] Unity: a normal craft visibly rotates around its centre of mass, not an endpoint (manual
      check — describe what you observed).
- [ ] `CraftAssembly`'s CoM-rebase is correct against a hand-built asymmetric fixture.
- [ ] `MomentOfInertia` matches an independently worked-out value for a hand-built fixture.
- [ ] `AttitudeState.Integrate` matches the analytic prediction for constant torque and is
      unchanged under zero torque.
- [ ] `VesselAeroSampler`'s net torque direction is correct for an asymmetric two-part fixture and
      zero for a symmetric one.
- [ ] The double-counting question (flat `AeroProfile` drag vs. per-part `VesselAeroSampler`) is
      resolved explicitly and documented — not silently merged.
- [ ] Every pre-existing test in `tests/Periapsis.Sim.Tests/` still passes with attitude dynamics
      absent/disabled.
- [ ] The stable-vs-unstable craft integration test demonstrates the described divergence in
      `AngularVelocity`/orientation using real (`019`) atmosphere data.
- [ ] Repo-wide grep for `FlightControls.Attitude`/`.Integrate` usage — every call site updated,
      none silently left reading stale kinematic attitude as ground truth.
- [ ] `tools/Headless` can fly with attitude dynamics enabled and prints orientation/angular-
      velocity telemetry; a rough per-step performance number is reported for a realistic part
      count.
- [ ] No file under `format-docs/`, `unity-merged/`, or `decompiled/` touched. `unity/Assets`
      touched only if Block 1's assumption about `PartVesselRenderer.cs` needing no change turns
      out to be wrong (state clearly if so, and why).
- [ ] Since this touches `sim/`/`data/`, run `unity/sync-plugins.ps1` before considering the plan
      done, per the project's standing rule.
