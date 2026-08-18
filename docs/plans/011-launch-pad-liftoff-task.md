# 011 — Launch Pad Liftoff — Task

Read [`docs/plans/011-launch-pad-liftoff.md`](011-launch-pad-liftoff.md) first. This is plan
010's optional §S8 done properly, plus a visible platform to stand on, plus the real KSC pad
coordinate now that `docs/17-ksc-facility-data.md` exists on `main`. Nothing here needs new
physics — `CraftSpawn.ToSurface`, `CraftSpawn.SurfacePhysicsState`, plan 007's `BodyFixedFrame`,
and plan 010's flight controls already exist and are correct; this task wires them together and
fixes the two places they'd otherwise disagree.

**Standing rules.** Zero `UnityEngine` in `sim/`. Stop before commit. `dotnet test Periapsis.sln`
after touching `sim/`; `unity/sync-plugins.ps1` before Play mode. Do not touch S6 (close-up
Factor) or attempt to resolve the `[P]` east-axis question in `17` §7.3 — both are explicitly out
of scope, see the plan's Decisions/Future Enhancements.

---

## Block 1 — A body-fixed pad position, real or fallback

**Files:** `sim/Vessel/CraftSpawn.cs`, `sim/Presentation/DemoFreePlaySession.cs`

### Build

- `CraftSpawn.ToSurface` and `CraftSpawn.SurfacePhysicsState`: take an explicit body-fixed
  position parameter instead of hardcoding `+X`. Keep a default that reproduces today's `+X`
  behaviour for every existing caller (`tools/Headless`, existing tests).
- `DemoFreePlaySession`: resolve the position to pass. When the loaded catalogue is the stock one
  (real install configured), compute it from `LaunchPadLevel1`'s coordinate — latitude
  −0.096910°, longitude −74.557674° (`docs/17-ksc-facility-data.md` §7.3, carry its `[P]` label
  forward in a code comment, don't drop it) — plus whatever `BodyElevationSampler` reports for the
  home body at that latitude/longitude, plus the pad's own 24.835 m height above the plateau
  (`17` §7.2), through plan 007's `BodyFixedFrame` (latitude, longitude, radius) → Cartesian
  conversion. Otherwise (synthetic demo catalogue) fall back to `CraftSpawn.ToSurface`'s default
  `+X` point.

### Tests

- `CraftSpawn`'s new position parameter round-trips: a non-`+X` position produces a vessel state
  at that position, not at `+X`.
- The stock-vs-demo resolution picks the right source (can be tested at the resolution-function
  level without spinning up a whole session, if that's cleaner).

### Accept

`dotnet test` green. Existing `CraftSpawn`/`DemoFreePlaySession` callers that don't ask for pad
spawn are bit-for-bit unaffected.

---

## Block 2 — Pad-spawn support in `DemoFreePlaySession`, seeded eagerly

**File:** `sim/Presentation/DemoFreePlaySession.cs`

### Build

- Add an opt-in pad-spawn path to `Create` (default off, so every existing caller is unaffected).
  When requested, spawn the primary vessel with `CraftSpawn.ToSurface` at the position from
  Block 1.
- Build the vessel's `FlightSession` as a **physics-mode session from the moment of creation** —
  from `FlightSession.FromPhysics(CraftSpawn.SurfacePhysicsState(...), ...)`, the true `v ≈ 0` pad
  state — the same eager sequencing `tools/Headless`'s `--surface --physics` path already uses.
  Do **not** seed lazily on the first `StepPowered` call: until a physics session exists, `Step`
  falls through to `World.AdvanceRails`, which would treat `ToSurface`'s bookkeeping elements as a
  real circular orbit at radius `R + clearance` and move the vessel at that orbit's (very fast,
  this close to the surface) speed before the player ever touches throttle. Every later re-entry
  into physics after this first session ends (an SOI change, a rails handoff after coast) keeps
  using today's `FromRails` path unchanged — this only changes how the *very first* session for a
  pad-spawned vessel is built.
- `SeedAttitude`: when seeding for a pad-spawned vessel at zero velocity, return an attitude whose
  forward vector is the radial-outward direction at the pad's body-fixed position from Block 1,
  instead of `Quat.Identity`. Every existing (orbit-spawn) call site is untouched — it never hits
  the zero-velocity branch.

### Tests

`tests/Periapsis.Sim.Tests/DemoFreePlaySessionFlightTests.cs` — add cases, don't restructure
existing ones:
- Pad spawn's initial state has `|v| ≈ 0` (not a circular-orbit speed derived from the fictional
  bookkeeping elements).
- Stepping several frames at zero throttle right after a pad spawn leaves the vessel essentially
  where it started (proves the eager physics seed is what's running, not `AdvanceRails` over the
  bookkeeping orbit).
- A burn from the pad raises altitude/SMA, same shape as the existing orbit-spawn throttle tests.
- Existing orbit-spawn tests still pass unmodified.

### Accept

`dotnet test` green. Pad spawn starts stationary and stays stationary until throttled; a burn
behaves like a real liftoff, not an instant orbital-speed jump. Orbit-spawn behaviour (default) is
bit-for-bit unchanged.

---

## Block 3 — The platform

**File:** `unity/Assets/Periapsis/Scripts/LaunchPad.cs` (new)

### Build

- A simple box primitive ("a square sticking out of the ground") positioned via
  `DisplayScale.GetVesselDisplayPosition`-style Factor + Y↔Z placement at the same resolved
  body-fixed point Block 1 computes (real KSC coordinate or demo fallback), sized and vertically
  offset so it visibly sits on the ground there (partially embedded, not floating above or fully
  buried).
- Give it a screen-size floor built the same way `VesselDisplay.DisplayScaleUniform` already does
  for craft (same shape, own constants) so it's findable at SOI-tier zoom; return/hide at
  System-tier zoom exactly like craft already do (plan 010 §S5).
- One static platform only — no VAB, no runway, no other scenery; not the real KSC building
  geometry (`17` §1: scene-baked Unity meshes, not `.mu` parts — out of reach here regardless).

### Accept

Platform is visible near the body at SOI/mid zoom, findable next to the pad; gone at full-System
zoom. Not floating, not fully sunk into the ground.

---

## Block 4 — Wire it up

**Files:** `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs`,
`unity/Assets/Periapsis/Editor/SceneBuilder.cs`

### Build

- `DemoFreePlayHost`: new inspector field selecting pad-spawn mode, threaded into the
  `DemoFreePlaySession.Create(...)` call. On by default for the FreePlay scene.
- `SceneBuilder.BuildFreePlayScene()`: instantiate/attach the new platform component alongside the
  existing renderers (`PartVesselRenderer`/`PlaceholderRenderer`, `BodyRenderer`, etc.) — scenes
  are code-generated here, never hand-edited.

### Accept

Press Play in the FreePlay scene: craft starts parked on the visible platform, not floating, not
already moving.

---

## Block 5 — TWR and a "reached space" indicator

**Files:** `sim/Presentation/DemoFreePlaySession.cs`, `unity/Assets/Periapsis/Scripts/DebugOverlay.cs`

### Build

- `DemoFreePlaySession`: expose the session's thruster (or just its `ThrustForceNewtons`) publicly
  — it's private today and `DebugOverlay` needs it.
- `DebugOverlay`: add a TWR line — current thrust (`ThrustForceNewtons × current throttle`, i.e.
  what's actually being produced right now, not the full-throttle capability figure) divided by
  current weight (`inventory.TotalMass × local gravitational acceleration`, computed the same way
  the sim's own two-body gravity already does: `μ / r²` at the vessel's current distance from its
  dominant body).
- `DebugOverlay`: add a named altitude constant (70,000 m) and a label that appears once the
  existing `altM` readout crosses it. This is a readable milestone marker, not a physics change —
  no atmosphere/drag model exists yet, so nothing else about the sim behaves differently on either
  side of the line.

### Tests

Unity-only change (`OnGUI`), no `sim/` test coverage beyond confirming the new
`DemoFreePlaySession` getter compiles and returns the right value for a known thruster/throttle —
if that's easy to assert directly, add it; don't force a Unity-dependent test into
`Periapsis.Sim.Tests`.

### Accept

TWR reads 0 at zero throttle and rises with throttle; the "reached space" label appears exactly
once altitude crosses 70 km, not before, not tied to any other behaviour change.

---

## Order to implement

Block 1 (position resolution) → Block 2 (pad-spawn + eager seeding, depends on Block 1) can
overlap with Block 3 (platform visual, only depends on Block 1's position, not Block 2's session
changes) and Block 5 (overlay, independent of everything else — it only reads existing session
state plus one new getter) → Block 4 (wiring, depends on Blocks 1–3).

## Manual verification (after all blocks, in the Editor)

1. Press Play: craft is parked on the platform.
2. Throttle up: craft lifts off, climbing without an unexpected sideways slew. TWR reads a
   sensible non-zero value; if it reads below 1 and the craft doesn't lift off, that's the
   expected diagnosis, not a bug to chase.
3. Pitch through a gravity turn with plan 010's existing controls; orbit line reshapes live.
4. Reach and hold a stable orbit — altitude and speed settle to a circular-orbit match.
5. Watch the overlay's "reached space" label appear at 70 km altitude.
6. Toggle pad-spawn off: behaviour matches `main` today (starts in orbit, as before).

## Context files

`sim/Presentation/DemoFreePlaySession.cs`, `sim/Vessel/CraftSpawn.cs`,
`sim/Physics/FlightSession.cs`, `sim/Resources/SimpleThruster.cs`, `sim/Frames/BodyFixedFrame.cs`
(plan 007's lat/lon/radius ↔ Cartesian conversion — reuse it, don't re-derive),
`data/Scene/BodyElevationSampler.cs` (home-body elevation at a given lat/lon),
`tools/Headless/Program.cs` (the existing `--surface --physics` path — the reference recipe this
task mirrors for the interactive session), `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs`,
`unity/Assets/Periapsis/Scripts/VesselDisplay.cs` (`DisplayScaleUniform` — the shape to reuse for
the platform's screen-size floor), `unity/Assets/Periapsis/Scripts/DisplayScale.cs`,
`unity/Assets/Periapsis/Scripts/DebugOverlay.cs` (existing `alt`/throttle/fuel readout — TWR and
the space label are additions to this, not a rewrite),
`unity/Assets/Periapsis/Editor/SceneBuilder.cs`,
`docs/plans/010-interactive-flight.md` (§S5, §S8), `docs/plans/007-surface-character-and-gravity.md`
(the closest precedent for a body-fixed, non-rotating pad point),
`docs/17-ksc-facility-data.md` §3.2, §7.2–§7.3 (the KSC site direction and composed pad
coordinate this task consumes as a cited constant).
