# 020-vessel-attitude-dynamics-task.md — Implementation task

Read `docs/plans/020-vessel-attitude-dynamics.md` for full architectural context before starting.
This task doc assumes you've read it. Implement all blocks below. Follow existing conventions
strictly (readonly record structs for value types, static classes for pure functions, XML doc
comments, `Guard.ThrowIfNull`). **Stop before committing.**

Reminder from `CLAUDE.md`: this is Activity A's implementation phase (clean-room engine). Do not
read `unity-merged/`, `decompiled/`, or `RECONSTRUCTION-NOTES.md`.

This plan depends on `docs/plans/019-atmosphere-and-drag.md`'s work (`sim/Aero/DragCubeSampler.cs`,
`LiftingSurfaceSampler.cs`, `StockAtmosphere.cs`, `AtmosphereSource.cs`, `data/Physics/
PhysicsConfig.cs`) — confirmed already merged to `main` (commit `3186d83`) as of this task doc's
last update; the `atmosphere-drag-lift` branch no longer exists. No pre-flight check needed.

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
- **Frame warning, checked and confirmed real:** `CraftAssembly.CentreOfMass` is computed in
  *assembly frame* (`ComputeCom` sums raw `LocalPose.Position`, before any basis change).
  `SimPresentationAdapter.BuildRenderParts` only converts each part to *body frame* via
  `CraftAssembly.AssemblyToBodyPose` at render time (`SimPresentationAdapter.cs` ~line 167) — the
  conversion has not happened yet at the point `CentreOfMass` is computed or consumed elsewhere.
  Do the CoM rebase (subtract `CentreOfMass` from each part's `LocalPose.Position`) **in assembly
  frame, before** `AssemblyToBodyPose` is applied — i.e. produce a rebased list of
  `CraftAssemblyPart`s in assembly frame, and let the existing `BuildRenderParts` conversion run
  on that rebased list unchanged. Subtracting a body-frame-converted CoM from an assembly-frame
  position (or the reverse) silently produces a plausible-looking but wrong pivot — there is no
  runtime error to catch this, only a wrong rotation centre in Unity. Verify with a hand-built
  fixture where CoM and body-frame conversion would disagree if the order were swapped (e.g. a
  part with a non-trivial `rot`), not just an axis-aligned one where the bug wouldn't show.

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

**Checked and confirmed real, not a hypothetical:** grepping the repo for any existing join
between `DragCubeSet`/`PartDragCubes` (keyed by full catalogue `url`, e.g.
`.../SP-10C/solarPanelSP10C`) and `CraftAssemblyPart.PartName` (the short, instance-id-stripped
name from `CraftDocument.GetPartName()`, e.g. `mk1pod_v2`) turns up nothing — `019` never needed
this join, since `DragCubeSampler` takes an already-resolved `DragCube` from its caller. This is
new plumbing this plan must build, not an existing lookup to find. A silently-failing match (e.g.
guessing the join key wrong) would make `VesselAeroSampler` net to zero torque for *every* part —
which would make the Block 4 stable-vs-unstable acceptance test pass for the wrong reason (no
torque on either craft, rather than correctly-modeled torque on both). Do not let that pass
silently: as part of this block's test, assert a nonzero match count against the real parts
catalogue (not just the hand-built fixture, which can use synthetic names that trivially match)
and report matched/total, the same denominator discipline the project's specs already require.

**Test:** hand-built two-part fixture (one drag-cube-bearing part fore of CoM, one aft, distinct
areas) — confirm net torque direction matches which side has more drag, and that a symmetric
fixture (equal drag fore and aft) nets to zero torque. Separately, against the real parts
catalogue/`PartDatabase.cfg`, confirm a nonzero fraction of a realistic craft's parts actually
resolve a drag cube (report the count, don't just assert `> 0`).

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

### Block 6 — Anchor the vessel's tracked position at true CoM (correction, added after Blocks 1-5 landed)

**Why this block exists:** manual in-Unity testing after Blocks 1-5 landed showed the craft rotating
around a point clearly outside the visible mesh (reported: "half an engine length below the
engine"). Investigation found the real cause is NOT anything in Blocks 1-5's own math — it's that
`sim/Vessel/CraftSpawn.cs`'s `useAssemblyCom` flag computes `CraftAssembly.CentreOfMass` but never
uses it to place the vessel. `CraftSpawn.cs`'s own doc comment says so directly (~line 38-39):
*"orbit still places the single point-mass vessel at radius (R+h); CoM is assembly bookkeeping."*
The computed CoM is stored in `CraftSpawnResult.AssemblyCentreOfMass` and never read by anything.
`ToSurface` places the vessel at the arbitrary point `R + padClearanceMetres` on `+X` (or at an
explicit `bodyFixedPosition`, which is what `DemoFreePlaySession.cs` actually uses in the real
flight path) — a point with no relationship to the craft's mass distribution.

Since Block 1 re-expresses every rendered part's position relative to `CentreOfMass`, the
presentation root's world position (== wherever `PhysicsState`/`RailsVessel` places the vessel) is,
by construction, "where the true CoM is" as far as the render pipeline is concerned. If
`CraftSpawn` places that root somewhere that ISN'T the true CoM, the mesh (correctly shaped
around CoM internally) ends up rigidly offset from the point Unity actually rotates — exactly the
reported bug. This is a pre-existing gap in `CraftSpawn` (the dead `AssemblyCentreOfMass`
bookkeeping field looks older than this plan), but Block 1 is what makes it visible, since nothing
meaningfully rotated the rendered mesh as a rigid body before this plan.

**The fix, scoped to avoid breaking pad placement:** `ToSurface`'s ground-clearance semantics
(`padClearanceMetres`, and the `bodyFixedPosition` real-flight path) were written assuming the
tracked point sits at the pad surface + a small clearance — i.e., they implicitly assume "the
tracked point ≈ the bottom of the craft," not CoM. Fix this by computing, once, the offset (along
the craft's own nose axis) from `CentreOfMass` back to the aft-most (lowest, engine-end) part
position — call it the aft clearance — and use it to correct the *radial magnitude* of the pad
placement so the craft's aft end (not CoM) sits at `R + padClearanceMetres` / the given
`bodyFixedPosition`'s original radius, while the *tracked point* (what gets returned as the
vessel's position, and therefore the render root) sits at CoM, correspondingly further out along
the same radial direction. This assumes the craft's nose points along the radial "up" direction at
spawn (the standard rocket-on-a-pad initial condition already assumed elsewhere in this codebase,
e.g. Block 5's `FlightControls.LookRotation`-based initial attitude) — state this assumption
explicitly in the new code's doc comments rather than silently relying on it.

Concretely:
- Add a method to `sim/Craft/CraftAssembly.cs` (or expose as a property computed in `Build`)
  computing, in ASSEMBLY frame (nose = +Y per the existing `AssemblyToBodyBasis` convention — do
  NOT convert to body frame for this, stay in `CraftAssembly`'s native frame like `ComputeCom`
  does), the offset from `CentreOfMass.Y` to the minimum `LocalPose.Position.Y` among all parts.
  This is a point-mass-origin approximation (no real mesh bounds available in `sim`/`data`, unlike
  Unity's `PartVesselRenderer.ComputeGroundOffset`, which has actual renderer bounds) — document
  this as a deliberate, documented simplification consistent with the rest of this plan's
  approximations, not a precision claim.
- In `sim/Vessel/CraftSpawn.cs`'s `ToSurface` (the core overload, both the default-`+X` branch and
  the `bodyFixedPosition` branch — `DemoFreePlaySession.cs` uses the latter, so both must be
  fixed): when `useAssemblyCom` is true, add this aft-clearance offset to the placement radius
  along the same direction (`+X`, or `bodyFixedPosition.Normalized`), so the final tracked
  position/magnitude is `originalMagnitude + aftClearance` in the same direction. When
  `useAssemblyCom` is false, behavior must be byte-identical to today (no regression for existing
  callers that don't use assembly CoM).
- `ToCircularOrbit`/`ToCircularOrbitRadius`: leave unchanged — there is no ground-clearance
  constraint for an orbital spawn (any point along the chosen orbit is an equally valid definition
  of "where CoM starts"), so no correction is needed there. Add a one-line doc comment explaining
  this explicitly, so a future reader doesn't mistake the asymmetry with `ToSurface` for an
  oversight.
- Update `CraftSpawnResult.AssemblyCentreOfMass`'s doc comment — it's no longer purely inert
  bookkeeping once `ToSurface` consumes it for placement.

**Test requirement:**
- `CraftAssembly`'s new aft-clearance method: hand-built fixture with known part positions and
  masses, confirm the computed offset matches an independently hand-worked value.
- `CraftSpawn.ToSurface`: hand-built craft with a known CoM-to-aft-offset, spawned with
  `useAssemblyCom: true` and an explicit `bodyFixedPosition` (matching the real flight code path),
  confirm the resulting vessel position's magnitude equals `originalMagnitude + aftClearance` along
  the same direction. Confirm `useAssemblyCom: false` behavior is unchanged (regression test against
  existing `CraftSpawn` tests).
- An end-to-end numeric check (not a Unity visual check, which nobody in this chain can run): using
  Block 1's `RebaseToCentreOfMass` + this block's corrected `CraftSpawn.ToSurface` placement,
  confirm that "the true CoM, expressed relative to the render root" comes out to (near-)zero — the
  actual mathematical statement of "the pivot is inside the mesh, at its true centre of mass."

### Block 7 — Weight CoM/inertia by wet (dry + propellant) mass, not dry mass alone

**Why this block exists:** after Block 6 fixed the vessel's tracked position to actually anchor at
`CraftAssembly.CentreOfMass` (previously it was anchored at an arbitrary pad/orbital reference,
unrelated to CoM), manual in-Unity testing still shows the craft rotating around a point at the
very bottom (aft/engine end) of the craft — no longer *outside* the mesh (Block 6 fixed that part),
but still visibly wrong for a normal rocket, where CoM should sit somewhere in the tank stack, not
at the engine.

**Root cause:** `CraftAssembly.ComputeCom` (and therefore `CraftAssembly.CentreOfMass`, and
`MomentOfInertia.Compute`, which weights by the same per-part `Mass`) weights every part by its
**dry (structural) mass only** — see `PartDefinition.Mass`'s own doc comment ("Dry mass from key
`mass`"). It never adds propellant/resource mass. For a typical rocket, a fuel tank's dry mass is a
small fraction of its full mass (commonly ~1/8 by stock convention), while an engine's mass is
entirely dry — so weighting by dry mass alone systematically pulls the computed CoM toward the
engine and away from the (mostly-fuel-mass) tanks, exactly matching "sits at the bottom of the
craft." This is a pre-existing limitation of `CraftAssembly` (it predates plan 020), surfaced now
because Blocks 1 and 6 are what first made this value a real, visible rotation pivot.

The plumbing to fix this already exists and is already used elsewhere: `sim/Craft/
CraftResourceBuilder.cs`'s `ResourcesForInstance(craftPart, definition)` already resolves a craft
part instance's `RESOURCE` children (or its catalogue definition's, when the instance has none) into
`PartResourceSpec` records with `Amount`; a resource name→density map (the same
`IReadOnlyDictionary<string, double> resourceDensities` already threaded through `CraftSpawn.cs`,
`DemoFreePlaySession.cs`, and `tools/Headless/Program.cs`) converts that into a mass. Per-craft
totals are already computed this way in `CraftMassEstimate.EstimateWetMass`; this block does the
same arithmetic per PART instead of summed over the whole craft.

**The fix:**
- Extend `sim/Craft/CraftAssembly.cs`'s `Build` (and `ComputeCom`, which it calls) to optionally
  accept `IReadOnlyDictionary<string, double>? resourceDensities`. When supplied, each
  `CraftAssemblyPart`'s mass used for CoM weighting (and stored as `CraftAssemblyPart.Mass` — this
  is also what `MomentOfInertia.Compute` weights by, so fixing it here fixes both) should be
  **dry mass (from the catalogue, as today) + Σ density × amount** over that part instance's
  resources (via `CraftResourceBuilder.ResourcesForInstance`), not dry mass alone. When
  `resourceDensities` is null/omitted, behavior must be **byte-identical to today** (dry-mass-only) —
  this must be a strictly additive, opt-in change; every existing caller that doesn't pass densities
  keeps working exactly as before.
- Thread `resourceDensities` from every call site that already has it in scope into
  `CraftAssembly.Build`: `sim/Vessel/CraftSpawn.cs` (both `ToSurface` and `ToCircularOrbit` — they
  already receive `resourceDensities` as a parameter, just not passed to `CraftAssembly.Build` yet),
  `sim/Presentation/DemoFreePlaySession.cs` (already has `densities` in scope at its
  `CraftAssembly.Build(craft, effectiveParts)` call), and `tools/Headless/Program.cs` (already loads
  resource densities elsewhere for other purposes — reuse, don't reload).
- Do not attempt per-stage or time-varying CoM (i.e., CoM shifting as propellant drains over the
  course of a flight) — that is out of scope, a deeper change to how `CraftAssembly`/`WorldVessel`
  snapshot assembly parts (currently a static, spawn-time snapshot, not re-derived per step). Using
  full/initial propellant load for a static wet-mass CoM is a documented simplification, consistent
  with the level of approximation the rest of this plan already accepts (e.g. `MomentOfInertia`'s
  point-mass simplification) — state this explicitly in the new code's doc comments.

**Test requirement:**
- `CraftAssembly.Build`/`ComputeCom` with `resourceDensities` supplied: a hand-built craft with a
  known dry mass AND known resource amount/density per part, confirm the computed CoM matches an
  independently hand-worked wet-mass-weighted value (compute the expected value by hand in the
  test, not by asserting whatever the code produces).
- Regression test: the exact same craft/catalogue, called WITHOUT `resourceDensities` (or with it
  explicitly null), must produce byte-identical `CentreOfMass`/`Parts[i].Mass` values to before this
  block's change — run the existing `CraftAssembly`/`CraftSpawn` test suite before and after and
  confirm no diffs in any test that doesn't pass densities.
- An end-to-end check using a craft shaped like a typical rocket (heavy dry engine + light-dry/
  heavy-wet fuel tank stack above it) confirming that wet-mass CoM sits noticeably higher up the
  stack (further from the engine) than dry-mass CoM would have — this is the actual "did this fix
  the reported symptom" check.

### Block 8 — Debug markers: CoM and CoL toggle in the Unity flight scene (developer tooling)

**Why this block exists:** diagnosing the CoM-anchor bugs (Blocks 6-7) by reasoning about where a
rotation pivot "looks like it is" relative to a rendered mesh, across a chat round-trip each time,
is slow and error-prone. A direct, always-available visual marker lets the user confirm CoM (and,
for the same reason, CoL) placement instantly while iterating in the Unity Editor.

**CoM marker:** trivial, by construction. Since Block 1's `CraftAssembly.RebaseToCentreOfMass`
already re-expresses every part relative to CoM, the vessel root's own local origin `(0,0,0)` IS
the true CoM position — no new computation needed. Add a small, clearly-visible marker (a bright
sphere primitive, distinct color, e.g. yellow — matching the stock-game convention this project's
`format-docs/06-terminology.md` substitutes apply to, so pick a color rather than reusing any
trademarked name) as a child of the vessel root at local `(0,0,0)`, in `unity/Assets/Periapsis/
Scripts/PartVesselRenderer.cs`'s `EnsurePartRoot` (alongside where `FocusTarget.EnsureOn` is
already added).

**CoT marker (centre of thrust — corrected from an earlier CoL draft of this block; no aero data
needed at all):** a thrust-weighted average of every active engine's thrust-application point, in
the flight scene only, computed entirely in Unity using data already loaded there — no new sim-side
aero code, no `DragCubeSet`/`PhysicsConfig` loading required.
1. `PartVesselRenderer.cs` already identifies engine parts (`HasEngineModule(partDef)`, ~line 655)
   and already finds each one's thrust-application transform (`FindThrustTransform(clone, partDef)`,
   ~line 612) — reused as-is for the existing exhaust effect (`RebuildChildren`, "Block 8: exhaust
   effect"). Reuse the SAME transform reference for the CoT marker; do not re-derive it.
2. Each engine's weight is its `maxThrust` — parse it directly from `partDef.SourceNode`'s
   `ModuleEngines`/`ModuleEnginesFX` node (`GetValues("maxThrust")`, a plain double), mirroring the
   simple pattern already in `sim/Craft/DemoEngineModule.cs:126` (`TryGetDouble(child, "maxThrust",
   out var thrust)`) — a small local helper, not a dependency on that sim-side type (which parses
   considerably more than this needs — propellants, Isp curves — none of it required here).
3. Compute `CoT = Σ(maxThrust_i × transform_i.position) / Σ maxThrust_i` using Unity's own
   transform hierarchy directly (`root.transform.InverseTransformPoint(thrustTransform.position)`
   per engine, then weight-average the resulting root-local points) — do NOT route this through the
   sim-side assembly/body frame conversion `CraftAssembly.AssemblyToBodyPosition` uses for CoM/CoL;
   Unity's transform hierarchy already gives the correct root-local position for any live Transform
   in the scene, and reimplementing that conversion by hand here would be redundant and a needless
   source of frame-mismatch bugs.
4. If a vessel has no engine parts (or none with a positive `maxThrust`), there is no meaningful CoT
   point — hide the marker rather than showing one at the origin or some other default.
5. Add a third small bright sphere (a color distinct from CoM's and CoL's, e.g. cyan) as a child of
   `root`, positioned at the computed CoT point, alongside the CoM marker in `EnsurePartRoot`, and
   recomputed at the same per-layout-change cadence as the exhaust effects (`RebuildChildren`) since
   engine positions only change when the part layout changes, not every frame.

**Toggle:** a single key (recommend `L`, matching the convention this exact family of markers
normally uses — an interaction affordance, not project-authored text referencing the original game,
so this does not implicate the terminology substitution rule) toggling all markers' visibility
together (CoM and CoT — CoL is out of scope for this corrected block), read via the existing
`Keyboard.current`-based input pattern already used in `unity/Assets/Periapsis/Scripts/
DemoFreePlayHost.cs` (`ApplyFlightInput`/`HandleWarpKeys`) — match that convention, don't introduce
a different input-reading style.

> **Superseded 2026-09-01 (023c).** `L` was shipped as this toggle, but 023c needs it for RCS
> translate-right (the IJKL+HN block in `docs/plans/023-flight-hud-and-orbital-ops.md` §3).
> The debug-marker toggle moves to **`F9`**; 023c owns that rebinding. The reasoning above for
> why a bare key bind does not implicate the terminology rule still holds — only the key changed.

**Scope:** the flight scene only (`PartVesselRenderer`/`DemoFreePlayHost`), not the vessel-building
editor scene — a reasonable, separate follow-up if wanted later, not required here. A drag-cube-only
approximate CoL (as originally drafted in this block, before the correction) remains a valid Future
Enhancement if ever wanted, but is explicitly NOT part of this corrected block — do not build it.

**Test requirement:** none required at the sim layer (no sim-side code is added by this corrected
block). Manual verification only, same as other Unity-facing work in this plan — build the whole
solution and confirm the existing test suite still passes unchanged (it should be untouched by this
block).

### Block 9 — Same CoM/CoT debug markers, in the vessel editor (VAB) scene, with a UI button

**Why this block exists:** Block 8 built CoM/CoT debug markers toggled by a keypress, but scoped
only to the flight scene (`PartVesselRenderer`/`DemoFreePlayHost`). The user actually wanted this in
the vessel-building editor scene instead ("in the editor" meant the VAB-equivalent hangar scene, not
the Unity Editor application) — faster to test since it needs no launch/flight at all. This block
adds the same two markers there, via a UI button (this scene already has a toolstrip with buttons,
matching that convention rather than a keypress).

**Read first:** `unity/Assets/Periapsis/Scripts/VesselEditor/EditorPreviewRenderer.cs` in full (the
editor's own, much simpler part-rendering path — no per-vessel "root" GameObject, no flight-session
coupling; parts are children of `EditorPreviewRenderer`'s own `transform`, posed via
`CraftAssembly.BodyToAssemblyPose` back into the hangar's own assembly/VAB frame) and
`unity/Assets/Periapsis/Scripts/VesselEditor/EditorToolStrip.cs` in full (the existing
Place/Move/Rotate/Clear button toolstrip — `AddButton(parent, caption, onClick)` is the established
pattern to reuse for a new button, not a new UI mechanism). Also re-read Block 8's own section above
and its actual implementation in `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` (the CoM
marker there is trivial — root's local origin, by construction of Block 1's rebase; the CoT marker
computes a thrust-weighted average of engine thrust-transform positions via
`root.InverseTransformPoint(...)`, with `maxThrust` parsed via a small local helper mirroring
`sim/Craft/DemoEngineModule.cs`'s pattern) — port the same logic, adapted to this scene's simpler
structure (no `_vesselRoots`/`_comMarkers` dictionaries keyed by vessel index needed here — there is
exactly one previewed vessel in this scene at a time).

**What to build:**
1. In `EditorPreviewRenderer.cs`: a CoM marker (yellow sphere, same `CreateDebugMarker`-style helper
   as Block 8 — consider factoring it into a small shared static helper both files can call, rather
   than duplicating the primitive/material/collider-strip code verbatim, if that fits this codebase's
   existing conventions for small shared Unity utilities; otherwise a second copy is acceptable, this
   codebase already tolerates some duplication between the flight and editor renderers per this
   file's own header comment) parented at `this.transform`'s local `(0,0,0)` — trivially the true CoM
   for the same reason Block 8's flight-scene marker is.
2. A CoT marker (cyan sphere) computed the same way as Block 8: for each posed clone, if its
   `PartDefinition` (via `PartRegistry.Instance.TryGetTemplate(partName, out var tmpl)` →
   `tmpl?.GetPartDefinition()`, the SAME lookup `ApplyShroudVisibilityByNode` already uses — reuse
   it, don't invent a second one) has an engine module, find its thrust transform and `maxThrust`
   (the same `HasEngineModule`/`FindThrustTransform`/`GetMaxThrust`-equivalent logic from Block 8 —
   these are currently private to `PartVesselRenderer`; either make them `internal static` and share,
   or duplicate them here — check which fits this codebase's conventions better, e.g. whether
   `FindChildInHierarchy` is already duplicated between the two files, per line ~301 of this file,
   which suggests duplication between these two renderers is the established pattern here). Weight-
   average via `this.transform.InverseTransformPoint(...)`, exactly as Block 8 does with `root`.
   Recompute whenever `UpdateFromSnapshot` rebuilds/reposes parts (this scene has no separate
   "layout changed" signal the way flight does — every `UpdateFromSnapshot` call already diffs by
   index and only replaces/reposes what changed, so recomputing CoT on every call is fine here, this
   scene is not a per-frame hot path at flight-simulation rates).
3. In `EditorToolStrip.cs`: add one new toggle button (e.g. captioned "CoM/CoT", matching this
   toolstrip's existing plain-caption convention — a color name is fine, do not reference the
   original game's own marker terminology per the terminology rule) that calls a new public toggle
   method on `EditorPreviewRenderer` (reached via `GetComponent<EditorPreviewRenderer>()` on the same
   `VesselEditorController` GameObject, matching how `EditorToolStrip`/`VesselEditorController`
   already share components). Toggling should flip both markers' visibility together, defaulting to
   hidden.
4. If the previewed craft has no engines, hide the CoT marker rather than showing a default/origin
   point (same rule as Block 8).

**Test requirement:** none required (no sim-side code, matching Block 8's corrected CoT scope).
Manual verification only — build the whole solution and confirm the existing test suite still
passes unchanged (it should be untouched by this block, since it's Unity-side only).

### Block 10 — Fix the two real bugs in Blocks 8/9's debug markers

**Bug 1: the editor's "CoM/CoT" toolstrip button gives no visual feedback.** Confirmed by reading
`unity/Assets/Periapsis/Scripts/VesselEditor/EditorToolStrip.cs`: the button IS clickable (`AddButton`
never sets `interactable = false` on it, unlike the deliberately-disabled "Re-Root" button at
~line 76-79) — it just never visibly changes. Every button starts at the same dark-gray `IdleTint`
(~line 15, `(0.25,0.25,0.25,1)`); only Place/Move/Rotate get the green `OnTint` highlight applied,
in `Refresh()` (~line 115-123), based on the currently-selected tool. The CoM/CoT button was never
wired into that highlight logic, so it always looks identical regardless of state — indistinguishable
from looking disabled. Fix: add a public getter (e.g. `DebugMarkersVisible`) to
`EditorPreviewRenderer`, track a reference to the CoM/CoT button's `Image` in `EditorToolStrip`
(the same way `_placeImage`/`_moveImage`/`_rotateImage` already are), and have `Refresh()` apply the
same `SetHighlight`/`OnTint` treatment to it based on that getter's current value, so the button
visibly lights up when markers are shown and returns to idle when hidden.

**Bug 2: both scenes' CoM/CoT markers can be fully hidden inside solid part geometry.** A CoM sitting
inside a fuel tank's interior (a physically normal, expected position, not a bug in the CoM/CoT math
itself) is invisible today because `CreateDebugMarker` (both `PartVesselRenderer.cs`'s flight-scene
copy and `EditorPreviewRenderer.cs`'s editor-scene copy, per Block 9's established
duplication-over-sharing convention for these two files) sets a plain `Renderer.material.color` on
the sphere's default primitive material — fully opaque, normal depth testing, so it's occluded by
any part mesh in front of it, exactly like any other solid object. This project already has a
shader built for a similar problem — `unity/Assets/Periapsis/Shaders/NodeGizmo.shader`
(`Shader "Periapsis/NodeGizmo"`, referenced via `Shader.Find` in `AttachNodeVisualizer.cs`) — but it
only sets `ZWrite Off`, not a depth-test override, so it would still be occluded by opaque geometry
drawn before it; do not reuse it as-is (its existing behavior may be intentional for node markers,
which typically sit at a visible surface, not deep inside solid geometry) and do not modify it.
Instead add a NEW shader, e.g. `unity/Assets/Periapsis/Shaders/DebugMarker.shader` (`Shader
"Periapsis/DebugMarker"`), closely modeled on `NodeGizmo.shader`'s existing structure/conventions,
but with `ZTest Always` added explicitly (so it renders through/on top of anything, the correct
"always visible debug gizmo" idiom) in addition to `ZWrite Off`. Update both `CreateDebugMarker`
copies (flight and editor) to build their sphere's material from this new shader
(`Shader.Find("Periapsis/DebugMarker")`, falling back to `Shader.Find("Standard")` if not found —
mirror `AttachNodeVisualizer.cs`'s own existing fallback pattern at ~line 145-146) instead of
relying on the default primitive material, setting the shader's `_Color` property instead of
`Renderer.material.color`.

**Test requirement:** none (Unity-side rendering fix only, no sim-side code). Manual verification —
confirm in both scenes that the CoM (and CoT, when a craft has engines) markers stay visible even
when positioned inside a tank/pod's interior, and that the editor's CoM/CoT button now visibly
highlights when toggled on. Build the whole solution and confirm the existing test suite still
passes unchanged.

### Block 11 — Fix: attach-node markers visible in flight (unrelated to CoM, found via Block 8/9's debug markers)

Manual testing with Block 8's CoM/CoT markers (after Block 10's `groundOffset` fix corrected CoM
placement) turned up a separate, pre-existing bug: a persistent cyan-blue dot visible during flight
that the user correctly identified as an attach-node marker, not CoM/CoT — attach-node discs
(`AttachNodeVisualizer`, cyan-blue, `Periapsis/NodeGizmo` shader) are created on every loaded part by
default (`PartLoader.cs:266`), and only the vessel-editor's catalogue-browsing preview
(`PartPreviewRenderer.cs:100-102`) explicitly hides them via `SetNodesVisible(false)`. Flight
rendering (`PartVesselRenderer.cs`) never did, so every part showed its node markers mid-flight with
no purpose there. Fixed in `PartVesselRenderer.cs`'s `TryLoadPartClone` (the one place every
flight-rendered part clone passes through): call `SetNodesVisible(false)` on the loaded clone,
mirroring `PartPreviewRenderer.cs`'s existing pattern exactly. No sim-side change; no test required
(Unity-side only). `EditorPreviewRenderer.cs` (parts placed in the VAB during assembly, as opposed to
the catalogue-browsing list) is unaffected and continues to show node markers, which is wanted there.

### Block 12 — Two independent bugs still decoupling rotation from true CoM

**Confirmed via manual testing after Blocks 8-11:** the CoM/CoT debug markers now show the correct
position, but the craft still visibly does not rotate around that point, on the pad or in flight.
Investigation found two separate causes, both needing a fix — do not treat this as one bug with two
symptoms, they are architecturally independent and need independent verification.

**Bug A — `groundOffset` (a per-frame Unity-side render correction) conflicts with CoM-anchored
rotation.** `PartVesselRenderer.ReposeChildren` (~line 653) adds a constant `groundOffset` to every
rendered part's local Z so the mesh's lowest point visually touches wherever the presentation root
sits — `ComputeGroundOffset`'s own doc comment: "lifts the craft so its lowest rendered point sits at
the root." This was correct and necessary back when root was an arbitrary placement point unrelated
to the mesh's own shape (pre-Block-6). Now that Block 6 places the vessel's TRACKED position (and
therefore the presentation root — the only thing Unity actually rotates) at the true, mass-weighted
CoM, this render-only correction actively works against the plan's central goal: it shifts the
*entire rendered mesh* (true CoM included) away from root by a fixed, non-CoM-aware amount, so the
point Unity rotates (root) is no longer where the CoM visually sits within the shifted mesh. Block
10's marker fix (adding this same offset to the CoM marker) made the marker agree with the *shifted*
mesh, which is why it looked visually plausible relative to the parts — but that is not the same as
the marker's shown position coinciding with the actual rotation pivot (root itself).

Fix: remove `groundOffset`'s application to the rendered children in `ReposeChildren`, and remove
the compensating `+= groundOffset` additions this plan's own Block 10 added to the CoM marker and
the pre-existing `FocusTarget` marker (both become simply local `(0,0,0)`/an unweighted average with
no Z correction, since there is no longer a shift to compensate for). `ComputeGroundOffset` itself
and `_verticalOffsets` may become entirely dead code once nothing reads the value it stores — check
for other readers (grep the whole file) before deleting the computation itself; if something else
still needs the *concept* of "how far below root the craft's lowest point sits" for an unrelated
purpose, keep computing it but do not apply it to part/marker positions.

**Verify carefully, don't just assume:** work out, with actual numbers from a real spawned craft
(not just algebra), whether removing this render-time offset now makes the aft-most part's rendered
world height come out correctly grounded (at `R + padClearanceMetres`) purely from Block 6's
spawn-time `AftClearance` placement, with no Unity-side correction needed at all — the task doc's
own reasoning above claims this should hold given Block 6's math, but confirm it against a concrete
example rather than trusting the derivation blindly (the same discipline this plan has required of
every other claimed invariant).

**Bug B — `DemoFreePlaySession.PinToPad` bypasses Block 6's placement fix entirely, independent of
Bug A.** `PinToPad` (~line 784-798) resets the vessel's PHYSICS position directly to
`PadBodyFixedPosition` — a fixed, body-geometry-only pad location from `ResolvePadBodyFixedPosition`
(~line 302-330) that has no knowledge of the craft's CoM or `AftClearance` at all — every time the
vessel is judged to be resting on the pad (`IsRestingOnPad`/related state checks; find every call
site of `PinToPad`). This runs AFTER the initial, Block-6-corrected spawn placement
(`CraftSpawn.ToSurface(..., useAssemblyCom: true, ..., bodyFixedPosition: padPosition)` in this same
file's constructor path) and silently overwrites it with the uncorrected raw pad point whenever the
vessel is pinned — meaning any time the craft is sitting still pre-launch (the most common state a
player actually looks at it in), Block 6's fix is actively undone by this separate mechanism.

Fix: store the same `AftClearance` value `CraftSpawn.ToSurface` already computes (via
`CraftAssembly.Build(craft, effectiveParts, densities).AftClearance`, per Blocks 6/7) as a new field
on `DemoFreePlaySession` (computed once at construction, the same place `PadBodyFixedPosition` itself
is first resolved), and have `PinToPad` apply the same "extend the pad radius outward by
`AftClearance`" correction `CraftSpawn.ToSurface`'s `bodyFixedPosition` branch already does, instead
of pinning directly to the raw, uncorrected `PadBodyFixedPosition`. Grep the WHOLE file for every
other place that compares against `PadBodyFixedPosition.Magnitude` directly as a threshold
(`IsOnPadDeck` ~line 830-832, the `leaveRadius` check ~line 706-710, and any other occurrence) — each
of these encodes "how close to the pad counts as resting/landed/launched," and if the vessel's
ACTUAL corrected position is now offset from the raw pad point by `AftClearance`, these thresholds
must be re-derived consistently (e.g. compare against the SAME corrected radius, not the raw one) or
launch/landing detection will silently break. This is exactly the kind of cross-cutting risk that
needs the existing flight/spawn test suite (`tests/Periapsis.Sim.Tests/DemoFreePlaySessionFlightTests.cs`,
`SurfaceSpawnTests.cs`, and any other test touching `PinToPad`/`IsOnPadDeck`/pad-relative launch
detection) run before AND after, with a clear diff of any behavior change, not just "does it still
compile."

**Test requirement:**
- Confirm, with actual computed numbers (not just algebra), that removing Bug A's render offset
  makes a real spawned craft's rendered aft-most part sit at the correct grounded height with no
  Unity-side correction, per the "verify carefully" note above.
- A new or updated test confirming `PinToPad`'s corrected position accounts for `AftClearance`
  consistently with `CraftSpawn.ToSurface`'s own spawn-time placement — i.e., a craft that is spawned
  then later re-pinned to the pad (simulating whatever triggers `PinToPad` in practice) ends up at the
  SAME position both times, not silently different.
- Full run of every existing test in `tests/Periapsis.Sim.Tests/` and `tests/Periapsis.Data.Tests/`
  before and after, with an explicit list of what changed (if anything) and why each change is
  correct, not a bare pass/fail count. Launch/landing/pad-detection behavior is exactly the kind of
  thing that can silently regress here — call out specifically whether any test touching
  `IsOnPadDeck`/`IsLanded`/`IsRestingOnPad`/launch-detection changed its expected values, and why.

### Block 13 — Fix pad-clipping WITHOUT reintroducing Block 12's Bug A

**Confirmed via manual testing after Block 12:** rotation now correctly pivots on true CoM (Block
12's fix worked). New, separate, purely cosmetic issue: the craft now spawns partially embedded in
the pad surface (though enough of it still pokes out that launch/controls are unaffected). This is
the expected trade-off of removing the old `groundOffset` mechanism: `CraftAssembly.AftClearance`
(Block 6) is a **part-origin** approximation — it has no access to real mesh geometry, only each
part's own placement origin. A part whose actual rendered mesh extends beyond its own origin (the
textbook case: an engine's exhaust bell hanging below its attach-node origin) will clip into the
ground by exactly that unaccounted overhang, since nothing currently corrects for it.

**Do NOT bring back the deleted `ComputeGroundOffset`/`AccumulateLowestZ` mechanism as it was.**
That mechanism computed a real-mesh-bounds "how far to lift the craft" value and applied it to
every CHILD's local Z, while the presentation ROOT (the actual rotation pivot) stayed put — which is
exactly what decoupled rotation from true CoM (Block 12's Bug A). The correct fix must shift the
ROOT itself (which is exactly true CoM by construction), so the whole rigid mesh — CoM included —
translates together as one unit, preserving "root = true CoM, rotation pivots there" exactly. Do not
touch any child's local position in this block.

**The fix:**
1. Re-introduce a real-mesh-bounds measurement (the same kind of logic the deleted
   `ComputeGroundOffset`/`AccumulateLowestZ` used — actual `Renderer.bounds`, not part origins),
   computed once per part-layout change (same cadence as `RebuildChildren`), giving the REAL lowest
   rendered local Z among all children (root-relative, post Block-1-rebase, no offset applied —
   this is a MEASUREMENT, not a correction, at this stage).
2. Compute the residual: the sim's own placement (Block 6) assumes the aft-most part's local Z is
   exactly `-AftClearance` (verified numerically correct for that assumption in Block 12's own
   report). The residual correction needed is `realLowestZ - (-AftClearance)` — zero when a part's
   real mesh bounds happen to match its origin exactly (the common case verified in Block 12), and
   negative (needing a compensating upward shift) exactly when a mesh extends further down than its
   own origin. Store this per vessel (once per layout change), the same way `_verticalOffsets` used
   to be stored — but document clearly in the field's own doc comment that this now corrects ROOT's
   own position, never a child's.
3. Apply this residual as a one-time-per-layout-change ADDITION to root's own position in `PoseRoot`
   — translate along root's own local forward/radially-outward axis (the same axis `PoseRoot`'s
   rotation already aims outward, per the existing "aims radially outward" comment elsewhere in this
   file) by the residual distance. Get the units right: children's local positions are raw metres
   (cast directly from sim `Vec3` values, per `ReposeChildren`'s own doc comment — "we just cast
   double → float"), while root's own `localPosition` is in display-scaled units (`WorldScale.Factor`
   — see `DisplayScale.GetVesselDisplayPosition`'s own `* WorldScale.Factor` scaling and `PoseRoot`'s
   comment about overriding root's scale to `Factor` for children). The residual must be multiplied
   by `WorldScale.Factor` before being added to `t.localPosition`, or it will be four-plus orders of
   magnitude wrong at solar-system display scale. State explicitly, with real numbers, that you
   verified this unit conversion rather than assuming it.
4. This must be provably a no-op when a craft's real mesh bounds exactly match its part origins
   (residual = 0), matching Block 12's already-verified baseline exactly — do not regress that.

**Test requirement:** none possible at the sim layer (this is entirely a Unity rendering
measurement/correction — real mesh bounds don't exist in `sim`/`data`). Manual verification only.
Build the whole solution and confirm the existing test suite still passes unchanged (should be
untouched, since this block is Unity-side only).

### Block 14 — Fix: gimbal animation discards the model's authored rest rotation

**Confirmed via manual testing after Block 13:** multiple gimbal-capable engines show their nozzle
rotated ~90° relative to the rest of the craft, but only in flight (`PartVesselRenderer`), never in
the vessel editor (`EditorPreviewRenderer`). Root cause: `PartVesselRenderer.ApplyGimbalAnimation`
(~line 843) sets `gimbalTransform.localRotation = Quaternion.Euler(smoothedPitch, smoothedYaw, 0f)`
— an outright REPLACEMENT of the gimbal sub-transform's local rotation, implicitly assuming its rest
pose is Unity identity. This method runs every frame regardless of throttle (its own comment: "always
called so gimbals return to neutral when throttle = 0"), so every gimbal-capable engine's nozzle
transform gets stomped to identity-plus-deflection instead of (model-authored rest)-plus-deflection.
`EditorPreviewRenderer` never touches gimbal transforms at all (its own header comment: "no gimbal...
animation" — parts sit neutral/unpowered there), which is exactly why the editor shows the correct,
untouched model rotation and flight does not.

**The fix:** cache each gimbal transform's ORIGINAL `localRotation` once, at the point clones are
freshly instantiated in `RebuildChildren` (before `ApplyGimbalAnimation` has ever touched them) — the
same per-layout-change pass that already finds engine parts for the exhaust effect and (Block 8) the
CoT marker; extend it to also walk `EnginePartData.TryParseGimbal`'s gimbal specs for each engine part
and record `FindChildInHierarchy(clone.transform, gimbal.GimbalTransformName)`'s CURRENT
`localRotation` at that moment into a new per-vessel cache (a part can have more than one gimbal node
— "the twin-nozzle engine has one per nozzle" per `EnginePartData.cs`'s own doc comment — so key this
per gimbal-transform-name within the part, not just per part index). Then in `ApplyGimbalAnimation`,
compose instead of replace: `gimbalTransform.localRotation = restRotation * Quaternion.Euler(
smoothedPitch, smoothedYaw, 0f)`, reading `restRotation` from the new cache instead of assuming
identity. If no cached rest rotation exists for some reason (e.g. a lookup edge case), fall back to
today's identity-assuming behavior rather than throwing — but that should be the rare fallback, not
the normal path.

**Test requirement:** none possible at the sim layer (pure Unity animation code, no sim-side
involvement at all). Manual verification only — build the whole solution and confirm the existing
test suite still passes unchanged (should be untouched, this block is Unity-side only).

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
