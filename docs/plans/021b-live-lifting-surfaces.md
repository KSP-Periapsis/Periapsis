# 021b-live-lifting-surfaces.md — Wings and control surfaces finally produce lift

**Status: PLAN.** Companion task doc: `docs/plans/021b-live-lifting-surfaces-task.md`. Second of a
four-plan series (`021a`–`021d`) scoped together after testing `020`'s vessel-attitude work in Unity
surfaced several related gaps — see `021a-atmosphere-corotation.md`, `021c-part-shape-moment-of-
inertia.md`, and `021d-reaction-wheels-and-rcs.md` for the others. **Independent of all three** —
implement in any order, alone or in parallel. Follow-on to `019-atmosphere-and-drag.md` and
`020-vessel-attitude-dynamics.md`.

## Goal

Wings and lifting-surface parts on an assembled vessel actually generate lift and induced drag in
flight. Today a plane's wings render but contribute nothing aerodynamically — `020`'s own
`VesselAeroSampler` documents this outright as "skipped for v1, not heuristically guessed."

## Current state this plan builds on

- **`sim/Aero/LiftingSurfaceSampler.cs` (built in `019`) is a complete, unit-tested pure evaluator** —
  `Sample(curveSet, angleOfAttack, speed, mach, density, area, physics)` already implements the stock
  `lift`/`drag` curve composition from `Physics.cfg`'s own shipped comments, and
  `LiftingSurfaceSampler.Force` already turns a sample into a force vector. It is simply never called
  by anything that flies a real vessel.
- **`sim/Aero/VesselAeroSampler.cs`'s own remarks (from `020`) name the reason precisely**: grepping
  `data/Parts/PartDefinition.cs` and the rest of `data/Parts/` "turns up no parsed module-tag field
  that would identify such a part" — `PartDefinition` retains only `name`/`mass`/`title`/`category`/
  `attachRules` plus the opaque `SourceNode`, and `020`'s task doc explicitly told the implementer to
  "document this as skipped for v1 rather than inventing a heuristic."
- **The data needed already sits, unparsed, inside every part's own `SourceNode`.**
  `PartDefinition.SourceNode` (`data/Config/ConfigElement.cs`'s `ConfigNode`) retains the part's full
  config tree, including its `MODULE` child nodes — `Nodes` and `GetValues` already exist as generic
  accessors; nothing today walks them looking for a lifting/control-surface module.
- **The precedent for "join real per-part data into the aggregator" is exactly `020`'s own drag-cube
  work**: `VesselAeroSampler.ResolveByPartName` builds a part-name-keyed dictionary from
  `DragCubeSet`/`PartDragCubes` (keyed by `PartDatabase.cfg`'s `url` last segment) once, and `Sample`
  looks parts up in it per step. A lifting-surface join follows the identical shape, keyed off
  `PartDefinition`/its `SourceNode` instead of `PartDatabase.cfg`.

## Solution

A new reader in `data/Parts/` (parallel in spirit to `DragCubeSet`) walks each `PartDefinition.
SourceNode`'s child `MODULE` nodes and records, per part, whether it carries a lifting/control-
surface module and that module's own declared reference area and orientation reference — the exact
key names are confirmed by the implementer against a real part file with wings before writing the
parser, the same discipline `019`'s task doc required for `Physics.cfg`'s `LIFTING_SURFACE_CURVES`
nesting, rather than guessed here. Which of the four `LIFTING_SURFACE_CURVES` sets (`Default`/
`BodyLift`/`CapsuleBottom`/`SpeedBrake`) a given part uses is likely a fixed default (`Default`)
unless the module data itself names one — mirroring `VesselAeroSampler`'s existing
`DefaultDragCubeLabel` convention for the equivalent drag-cube question, and flagged below as an open
question rather than a silent guess. `VesselAeroSampler.Sample` gains the same per-part treatment it
already gives drag cubes: for every part with lifting-surface data, rotate the shared vessel-frame
relative wind into that part's frame (the same `partToVessel` composition drag cubes already use),
derive angle of attack against the part's own reference orientation, call `LiftingSurfaceSampler.
Sample`/`Force`, and fold the result into the same running `NetForce`/`NetTorque` the drag-cube path
already accumulates — extending an existing aggregator's sum, not building a second one. Every call
site that already passes `dragCubesByPartName` into `VesselAeroSampler.Sample`
(`sim/Physics/PhysicsIntegrator.cs`, `sim/Physics/PoweredPhysics.cs`, `sim/Physics/FlightSession.cs`)
needs the new lifting-surface join threaded alongside it, the same shape as adding one more parameter
next to `dragCubesByPartName`, not a new code path. **Control-surface deflection driven by player
pitch/yaw/roll input is explicitly out of scope for this plan** (named as Future Enhancement below) —
this wires up fixed-geometry lift only, the same scoping precedent `020` already set by treating
control torque as an idealized proportional stand-in rather than real per-thruster authority.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Parts/LiftingSurfaceData.cs` | New | Parses each part's `MODULE` nodes for lifting/control-surface data (area, orientation reference, curve-set) |
| `sim/Aero/VesselAeroSampler.cs` | Modify | Join and aggregate `LiftingSurfaceSampler` contributions into the existing net force/torque sum |
| `sim/Physics/PhysicsIntegrator.cs` | Modify | Thread the new lifting-surface join alongside the existing drag-cube join at every `VesselAeroSampler.Sample` call site |
| `sim/Physics/PoweredPhysics.cs` | Modify | Same threading, at this file's own call sites |
| `sim/Physics/FlightSession.cs` | Modify | Same threading, at this file's own call sites |
| `tools/Headless/Program.cs` | Modify | Lifting-surface force/torque telemetry for manual inspection |
| `tests/Periapsis.Sim.Tests/*` | New/Modify | Coverage per Verification below |
| `docs/09-simulation-core.md` | Modify | Record the lifting-surface module key names and curve-set convention actually confirmed against the corpus, in place, with reasoning |

## Implementation Order

1. Write and corpus-validate the new `MODULE` reader first (report matched/total parts, per this
   project's denominator discipline).
2. Extend `VesselAeroSampler.Sample` to accept and aggregate the new join.
3. Confirm against a hand-built winged fixture before any live-flight check.
4. Wire the new join through `PhysicsIntegrator`/`PoweredPhysics`/`FlightSession`'s call sites.
5. `tools/Headless` telemetry, then full regression pass.
6. Spec correction (`docs/09-simulation-core.md`) recording the module shape and curve-set choice
   actually confirmed, per the project's provenance standard.

## Verification

**Functional tests**
- A hand-built two-part fixture (a fuselage plus a wing part with known lifting-surface data) flown
  at a nonzero angle of attack produces nonzero net lift, and, with the wing placed off-CoM, a
  nonzero net torque whose direction matches `LiftingSurfaceSampler`'s own already-tested sign
  convention.

**Regression tests**
- A craft with no lifting-surface parts (every pre-existing `VesselAeroSampler` fixture) produces an
  identical `NetForce`/`NetTorque` before and after — the new path contributes nothing when no part
  resolves.

**Corpus-wide acceptance**
- The `MODULE` reader reports "N of `<total parts with a MODULE node>`" resolved to lifting-surface
  data — not a sample count, per this project's standard.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Lifting-surface `MODULE` key names (area, orientation reference, curve-set) are unconfirmed until the implementer inspects a real winged part | Low — same category of risk `019` already carried for `Physics.cfg`'s curve nesting and resolved the same way | Task doc requires inspecting a real part file before writing the parser, not guessing key names here |
| Which `LIFTING_SURFACE_CURVES` set (`Default`/`BodyLift`/`CapsuleBottom`/`SpeedBrake`) a given part should use, absent clearer module data | Medium — wrong set changes lift/drag magnitude, not direction | Default to `Default` explicitly, name it as an open question rather than silently guessing a per-part mapping |
| New per-part lifting-surface evaluation adds to the same per-frame, per-part cost `020` already flagged for drag cubes | Medium at high part counts | A rough perf check at high part counts, not a full optimization pass |

## Future Enhancements (optional)

1. Control-surface deflection (ailerons/elevators/rudders responding to player pitch/yaw/roll input)
   as an active torque source — this plan wires up fixed-geometry lift only.
2. Resolve the `LIFTING_SURFACE_CURVES` set-selection question with real module data or behavioural
   observation, replacing this plan's `Default`-only convention.

## Out of scope here

Control-surface deflection input. Reaction-wheel/RCS torque (`021d`). Part-shape moment of inertia
(`021c`). Atmosphere co-rotation (`021a`).
