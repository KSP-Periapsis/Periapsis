# 020-vessel-attitude-dynamics.md — Real rotation: CoM pivot, and drag that can flip a craft

**Status: PLAN.** Companion task doc: `docs/plans/020-vessel-attitude-dynamics-task.md`. Follow-on
to `019-atmosphere-and-drag.md`'s "Future Enhancement 1" (vessel attitude/orientation tracking),
now scoped concretely at the user's request, deliberately simplified rather than full 6-DOF.

## Goal

Two user-visible fixes, delivered together because they share the same root cause:

1. **A vessel rotates around its own centre of mass**, not around whichever part happened to be
   placed first in the vessel editor.
2. **A vessel with too much aerodynamic drag off-axis from its centre of mass genuinely becomes
   unstable in flight** — it accumulates real angular velocity from real per-part aerodynamic
   torque and can tumble or flip, the way an unstable rocket does, rather than staying locked to
   whatever attitude the player last commanded. "Realistic feeling, but simplified" per the user:
   approximate rigid-body rotational dynamics, not scripted instability and not a full inertia-
   tensor/RCS/gimbal simulation.

## Why these two are one plan

Both need the same thing that doesn't exist yet: an authoritative centre-of-mass origin that
everything else (rendering, torque lever arms) measures from. Fixing the render pivot without
also building the torque model would just move the same missing concept from one bug to a second,
separate one a week later. `019` already computes per-body atmosphere/density and a per-part
`sample_drag_cube` force+torque; this plan is what turns that into something a vessel actually
feels.

## Current state this plan builds on

- **No physical rotational state exists anywhere.** `sim/Physics/PhysicsState.cs` is point-mass
  only (`DominantBodyId, Position, Velocity, UniversalTime, Mass`) — confirmed by reading it in
  full. `sim/Physics/FlightControls.cs`'s `Attitude` field is **pure kinematics**: pitch/yaw/roll
  rates rotate it directly (`FlightControls.Integrate`), with no mass, torque, or angular velocity
  involved, and no way for anything external (aerodynamic force, an unstable design) to perturb it.
  It is consumed **only for camera/presentation** (`sim/Presentation/SimPresentationAdapter.cs`,
  `RenderFrameSnapshot.cs`) — the actual translational integrator
  (`sim/Physics/PoweredPhysics.cs Step`) takes an explicit `thrustDirectionOverride: Vec3?`
  instead of reading `FlightControls` at all. Attitude and translation are fully decoupled today.
- **Per-part poses and centre of mass already exist and already flow end-to-end**, they're just
  not used for rotation. `sim/Craft/CraftAssembly.cs`'s `CraftAssembly.Build` reads each part's
  `pos`/`rot` from the `.craft` file into `CraftAssemblyPart(PartInstanceId, PartName, LocalPose,
  Mass)`, and computes `CentreOfMass` as the mass-weighted average (falling back to a plain
  position average when no part has a known positive mass). These poses flow through
  `WorldVessel.AssemblyParts` (`sim/World/World.cs`) → `SimPresentationAdapter.BuildRenderParts()`
  → `RenderVesselSnapshot.Parts` → Unity's `PartVesselRenderer.ReposeChildren()`, which sets each
  part's `localPosition`/`localRotation` every frame. **None of this is rebased to CoM** — parts
  stay in whatever frame the `.craft` file's own `pos` values used (typically the part placed
  first in the editor, at or near the origin), and the presentation root — the thing Unity actually
  rotates — is posed at that same non-CoM origin. `World.RebaseParts` *does* re-origin a part list,
  but only inside the docking-split path (splitting one vessel into two), keyed to "first part,"
  not CoM, and not used on the normal single-vessel render path at all.
- **`sim/Aero/DragCubeSampler.cs` and `LiftingSurfaceSampler.cs` (`019`) already return a force
  *and a torque*** for one part's drag cube / lifting surface, given a velocity direction expressed
  in that part's own frame. What's missing to turn this into a vessel-level effect: (a) a vessel
  attitude to rotate the vessel's velocity-relative-to-atmosphere into each part's frame in the
  first place (today nothing does this — `019` intentionally stopped at the single-cube, no-
  vessel-attitude level, see its "Why per-part force integration is out of scope"), and (b) summing
  every part's contribution into one net force and one net torque about the vessel's CoM.
- **`Physics.cfg`'s `angularDragMultiplier`** (parsed by `019`'s `data/Physics/PhysicsConfig.cs`)
  exists and is unused so far — a natural damping term for the new angular-velocity state.
- **Real per-body atmosphere/density** (`019`) is what makes dynamic pressure — and therefore aero
  torque — meaningful at real flight speeds; this plan is a direct downstream consumer of `019`'s
  work and depends on it being present (branch `atmosphere-drag-lift`, not yet merged to `main` as
  of this writing).

## Solution

### 1. Centre-of-mass–relative rendering (fixes the rotation-pivot bug)

Re-express every part's pose, and the presentation root pose, relative to the vessel's
mass-weighted `CraftAssembly.CentreOfMass` instead of the `.craft` file's own origin. This is a
rebase in the same spirit as `World.RebaseParts` (subtract an origin from every part's position,
in the same frame), just keyed to CoM instead of "first part," and applied on the normal render
path, not only the docking-split path. Landing this in `sim/Craft/CraftAssembly.cs` (as a method
alongside `ComputeCom`) keeps the one "how do we re-origin a part list" concept in one place for
both callers. `SimPresentationAdapter` then builds its render snapshot from the CoM-rebased poses.
Unity's `PartVesselRenderer.cs` needs no change — it already just applies whatever
`VesselBodyLocalPosition/Rotation` the snapshot hands it; the fix is entirely upstream of it.

### 2. A real rotational state, decoupled from — but combined with — player input

Add `sim/Physics/AttitudeState.cs`: `Orientation: Quat`, `AngularVelocity: Vec3` (pick one frame —
body or world — and document the choice; the existing `Quat.Rotate`/`FromAxisAngle` give you both
transforms either way). This becomes *the* vessel attitude going forward. `FlightControls` changes
role: instead of directly setting `Attitude` (today's kinematic override), its pitch/yaw/roll rates
become a **commanded** input that a simple proportional controller (an idealized SAS/RCS stand-in,
not per-thruster torque) converts into a control torque contribution — this is the plan's one real
architectural change to an existing type, called out explicitly because `FlightControls.Attitude`
currently means "the attitude" and after this plan it means "what the player is asking for."

### 3. A deliberately simplified moment of inertia

`I ≈ Σᵢ mᵢ · |rᵢ − CoM|²` — treat each part as a point mass at its own CoM-relative position (reuse
the same per-part mass/position data `CraftAssembly` already has), not each part's own rotational
inertia about its own axes. This is a documented simplification, not a claim of accuracy, and it's
what "simplified" means concretely in this plan: good enough that a long, thin craft is harder to
spin than a squat one, not a real inertia tensor.

### 4. Aggregate per-vessel aerodynamic torque

Once vessel attitude exists, each physics step: for every part carrying a drag cube (and,
separately, every part carrying a lifting surface), transform the vessel's velocity-relative-to-
atmosphere into that part's frame (`AttitudeState.Orientation` composed with the part's
`LocalPose.Rotation`), evaluate `DragCubeSampler`/`LiftingSurfaceSampler` (already built, `019`),
transform the returned force/torque back to the vessel frame, and accumulate: net force (this
either replaces or is reconciled against `019`'s existing flat per-vessel `AeroProfile` drag — a
design decision the plan flags below, not silently resolves) and net torque about CoM (lever arm ×
force, plus the cube's own torque term, summed over every part). Apply `angularDragMultiplier` as
a damping term on `AngularVelocity`. Integrate `AngularVelocity += (netTorque / I) · dt`; integrate
`Orientation` by the standard quaternion derivative from `AngularVelocity · dt`, normalizing after.

### 5. Why this produces a real flip, not a scripted one

Control torque (from player-commanded rates, item 2) and aerodynamic torque (item 4) feed the
*same* `AngularVelocity` state. A well-designed craft's control authority (or its own passive
aerodynamic stability — nose-heavy drag distribution relative to CoM) keeps `AngularVelocity` near
zero; a craft with too much side-on drag area far from CoM accumulates angular velocity faster than
control input and `angularDragMultiplier` damping can cancel, and it visibly tumbles. No special-
cased "you flipped" trigger anywhere — the instability is an emergent property of the same torque
balance every step, which is what makes it feel real rather than scripted, and is the plan's
central design intent worth testing for directly (see Verification).

### 6. Wiring into the existing step loop

`sim/Physics/PhysicsIntegrator.cs`, `PoweredPhysics.cs`, and `FlightSession.cs` advance
`AttitudeState` alongside `PhysicsState` in the same step. Thrust direction for an un-gimballed
engine can now be derived from `AttitudeState.Orientation` instead of requiring an explicit
`thrustDirectionOverride` — but that override stays available (tests/tools that want to bypass
attitude entirely still can), so nothing that already works regresses.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Craft/CraftAssembly.cs` | Modify | Add a CoM-relative rebase method alongside `ComputeCom` |
| `sim/Presentation/SimPresentationAdapter.cs` | Modify | Build render snapshots from CoM-rebased poses |
| `sim/Physics/AttitudeState.cs` | New | Orientation + angular velocity, the new physical rotation state |
| `sim/Physics/MomentOfInertia.cs` | New | Simplified `Σ mᵢ|rᵢ−CoM|²` estimate from `CraftAssembly` |
| `sim/Aero/VesselAeroSampler.cs` | New | Sums per-part `DragCubeSampler`/`LiftingSurfaceSampler` contributions into net vessel force + torque about CoM |
| `sim/Physics/FlightControls.cs` | Modify | Rates become a commanded input feeding control torque, not a direct attitude override |
| `sim/Physics/PhysicsIntegrator.cs` | Modify | Advance `AttitudeState` alongside `PhysicsState` |
| `sim/Physics/PoweredPhysics.cs` | Modify | Wire net aero torque + control torque into the attitude step; thrust direction can follow attitude |
| `sim/Physics/FlightSession.cs` | Modify | Thread `AttitudeState` through the session step API |
| `tools/Headless/Program.cs` | Modify | Flag to fly with attitude dynamics enabled; print orientation/angular-velocity telemetry |
| `tests/Periapsis.Sim.Tests/*` | New/Modify | Coverage per Verification below |

## Implementation Order

1. **CoM-relative rendering fix** (item 1) — independent of everything else, fixes the reported
   bug on its own, and gives the torque model its lever-arm origin for free once done.
2. **`AttitudeState` + `MomentOfInertia`** (items 2–3) — foundational types, no integration yet.
3. **`VesselAeroSampler`** (item 4) — pure function summing per-part torque/force, testable in
   isolation against hand-built fixtures before touching the integrator.
4. **Wire into `PhysicsIntegrator`/`PoweredPhysics`/`FlightSession`** (items 5–6) — the point where
   existing translational-only tests must keep passing unchanged when attitude dynamics are
   disabled/absent.
5. **`tools/Headless` wiring and a full unstable-vs-stable flight test** (Verification's
   functional test) — this is where the "does it actually flip" claim gets checked end to end.

## Verification

**Functional tests**
- Unity: launch a normal craft, confirm it rotates around its visual centre of mass, not an
  endpoint.
- Headless: two synthetic craft, same mass, same engine — one with a large flat drag-cube-bearing
  part far behind the CoM (a stabilizing fin arrangement) and one with the same part far *ahead*
  of the CoM (a destabilizing arrangement) — fly both through the same ascent profile at a dynamic
  pressure high enough to matter (`019`'s real Kerbin atmosphere) and confirm: the stabilizing
  craft's `AngularVelocity` stays bounded near zero, the destabilizing craft's grows and its
  `Orientation` visibly departs from prograde within the test's time budget. This is the plan's
  actual acceptance test for "realistic feeling."
- A craft with zero net torque (symmetric drag distribution around CoM) stays at whatever attitude
  the player commands, undisturbed by drag — confirms aero torque isn't just generic noise.

**Regression tests**
- Every existing test that constructs a `PhysicsState`/calls `PoweredPhysics.Step` without an
  `AttitudeState` (i.e. every pre-020 test) keeps passing unchanged — attitude dynamics must be
  additive, not a breaking change to translational motion when unused.
- Existing vessel-editor/`.craft` round-trip tests (plans 017/018) unaffected — this plan changes
  *where* parts are rendered relative to, not the editor's own authoring frame.

**Unit tests**
- `MomentOfInertia` against a hand-built craft with known part masses/positions, checked against
  the formula worked out independently.
- `VesselAeroSampler` against a hand-built two-part fixture (one drag cube fore of CoM, one aft),
  confirming the net torque direction matches which side has more drag.
- `AttitudeState` integration against a known constant torque (analytically predictable angular
  velocity growth) and against zero torque (orientation stays constant).

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Per-part rotational inertia is ignored (point-mass approximation) | Medium — a craft made of a few large parts will spin somewhat too easily relative to true stock behaviour | Documented explicitly as the "simplified" half of "realistic but simplified"; isolated in `MomentOfInertia.cs` so a real inertia tensor is a local upgrade later |
| Reconciling per-part aero force (`VesselAeroSampler`) against `019`'s existing flat `AeroProfile` drag — double-counting risk if both apply at once | High if unresolved silently | The plan explicitly flags this as a decision, not a silent merge: task doc requires either retiring the flat path when attitude dynamics are enabled, or documenting exactly how the two compose, before wiring into `PoweredPhysics` |
| Control authority is a simplified proportional torque, not real RCS/gimbal physics | Medium — "how hard can the player fight a flip" won't match stock numbers | Documented simplification; named as Future Enhancement to replace with real per-thruster torque |
| Per-part aero evaluation every step is a real per-frame cost at high part counts (`019` already flagged this) | Medium at high part counts | Task doc asks for a rough perf check on a realistically-sized craft before considering this done, not a full optimization pass |
| `FlightControls`'s meaning changes (attitude override → commanded rate input) | Medium — anything else reading `FlightControls.Attitude` as ground truth needs to switch to `AttitudeState.Orientation` | Task doc requires a repo-wide grep for `FlightControls` usage before finishing, the same discipline `019`'s Block 4 required for `ExponentialAtmosphere` |

## Future Enhancements (optional)

1. Real per-part rotational inertia tensor (replacing the point-mass sum).
2. Real per-thruster/RCS/gimbal torque instead of an idealized proportional control response.
3. Reaction wheels as an explicit torque source once parts carrying `ModuleReactionWheel`-like data
   are modeled.
4. Resolving `019`'s own deferred questions (Q5a face polarity, drag-cube composition formula)
   would directly improve this plan's torque accuracy, since it consumes the same evaluators.

## Out of scope here

Full 6-DOF rigid-body dynamics with a real inertia tensor. Real per-thruster/RCS/gimbal control
torque. Structural failure/breakup from excessive torque or aerodynamic force (a separate system,
`019` already named this out of scope for drag forces generally). Any change to `019`'s drag-cube/
atmosphere data or evaluators themselves — this plan is a consumer of them, not a revision.
