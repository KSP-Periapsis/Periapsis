# 011-launch-pad-liftoff.md — Start on the ground, fly to orbit

## Goal

Press Play and the craft is parked on a visible launch pad on the home body's surface — not
already coasting in orbit, which is what FreePlay does today. Throttle up, pitch through a
gravity turn using plan 010's existing flight controls, and reach a stable orbit. This is the
first time the interactive scene proves the whole flight loop end to end, on-camera, rather than
only headlessly.

Plan 010 (`010-interactive-flight.md`) built the craft, the controls, the orbit line, and the
camera. Its optional §S8 — "lift off from a standstill" — was left unattempted. This plan is
that section, done properly, plus the one thing that makes it readable: something to stand on.

## Problem

**FreePlay always starts in orbit, never on the ground.** `DemoFreePlaySession.Create`
unconditionally spawns the primary vessel with `CraftSpawn.ToCircularOrbit`
(`sim/Presentation/DemoFreePlaySession.cs`). There is no code path that starts a vessel parked,
so "launch" — the thing this project's own `docs/00-project-plan.md` §0 calls the wall — has
never actually been exercised in the interactive scene, only headlessly.

**A naive pad spawn would compute the wrong velocity on first burn.** `CraftSpawn.ToSurface`
already exists and is exactly what a pad spawn needs, but by its own doc comment it stores a
*fictional* circular-orbit element set purely for rails bookkeeping ("Rails elements are
re-elementised from that state for bookkeeping; physics free-play should prefer continuous
(r,v) over Kepler coast on the pad"). `DemoFreePlaySession.StepPowered` currently seeds the first
burn's physics state with `FlightSession.FromRails(entry.Vessel)` — which would read that
fictional circular orbit at radius `R + 2 m` and hand back whatever orbital velocity a circular
orbit at that radius implies, not the true `v ≈ 0` of a parked craft. `tools/Headless` already
avoids exactly this trap: its `--surface --physics` path seeds from
`CraftSpawn.SurfacePhysicsState` directly (`tools/Headless/Program.cs`), never through
`FromRails`. `DemoFreePlaySession` has no equivalent seed today.

**The zero-velocity attitude fallback points nowhere useful.** `DemoFreePlaySession.SeedAttitude`
returns `Quat.Identity` when the seed vessel's velocity is exactly zero. That branch is dead code
today, because an orbit spawn is never exactly stationary — but it is exactly the case a parked
pad vessel hits on its very first frame, and `Quat.Identity` has no relationship to "up" from the
pad's location.

**Nothing is rendered at the pad.** A parked vessel today would appear to float in empty space
next to the body — there is no ground marker, platform, or any geometry at the fixed point
`CraftSpawn.ToSurface` already uses.

**Rails would fling a "parked" vessel at orbital velocity before the player ever touches
throttle.** Worth being precise about, because it's easy to miss: `DemoFreePlaySession.Step`
calls `World.AdvanceRails` every frame the vessel isn't already in a physics session
(`_flight is { Mode: FlightMode.Physics }` is false and throttle is 0). `CraftSpawn.ToSurface`'s
rails elements describe a *circular orbit* at radius `R + clearance` — a real one, as far as
`AdvanceRails`'s Kepler propagator is concerned, with a real (and, this close to the surface,
very fast) orbital angular rate. Seeding the correct physics state only lazily, on the *first*
`StepPowered` call, does not prevent this: until the player throttles up, the vessel would sit on
rails and visibly shoot away from the pad at orbital speed, not "wait, parked." `tools/Headless`
sidesteps this because its `--surface --physics` path builds the `FlightSession` from
`CraftSpawn.SurfacePhysicsState` *immediately at spawn*, before the first `Step` ever runs — the
vessel is in physics mode (thrust may be zero, but the propagator is the real point-mass
integrator, not a fictional Kepler orbit) from frame one. `DemoFreePlaySession` needs the same
eager seeding, not a lazy one.

**The real launch-site coordinate is now available — as of the `main` merge — but only for the
stock catalogue, and with one stated confidence gap.** `docs/17-ksc-facility-data.md` (merged
into this branch from `main`) decodes the space centre's own placement (`[C]`, a stored direction
vector, home-body latitude −0.096910°, longitude −74.600388°) and, composed with the launch pad's
building-relative offset within the facility (`[C]` for the composition itself), arrives at the
pad's own geodetic position for each upgrade tier — e.g. `LaunchPadLevel1`: latitude −0.096910°,
longitude −74.557674°, height 24.835 m above the space centre's paved plateau (`17` §7.2–§7.3).
**The longitude carries a `[P]` label, not `[C]`**: the composition assumes the space-centre
frame's `+x` axis points east, which the document itself flags as the one unresolved link in an
otherwise-closed chain (`17` §7.3). This only applies when a *stock* body catalogue is loaded
(an install configured) — the synthetic demo catalogue (`bodyId = 2`) has no such facility, so a
demo-only session still needs the existing generic fixed point.

## Decisions already taken

- **Use the real KSC pad coordinate when a stock catalogue is loaded; fall back to the existing
  fixed point otherwise.** `LaunchPadLevel1` — latitude −0.096910°, longitude −74.557674°, height
  24.835 m above the plateau (`17` §7.2–§7.3) — plus the home body's own elevation at that lat/lon
  from the already-existing `BodyElevationSampler` (plan 006/007), composed via plan 007's
  `BodyFixedFrame` (latitude, longitude, radius) → Cartesian conversion. Recorded as a constant
  with a citation to `17` §7.3, **carrying that section's own `[P]` label forward** — this plan
  does not launder the east-axis assumption into an unqualified fact. Demo-only sessions (no
  install, synthetic `bodyId = 2`) keep `CraftSpawn.ToSurface`'s existing fixed `+X` point, since
  there is no real facility to place them at.
- **`CraftSpawn.ToSurface`/`SurfacePhysicsState` generalise to an explicit body-fixed position**
  instead of assuming `+X`, so both the real coordinate and the demo fallback go through the same
  path — one pad concept, two coordinate sources, not two code paths.
- **Pad spawn is opt-in on `DemoFreePlaySession.Create`, not a new default.** Existing callers
  (tests, any other host) keep today's orbit-spawn behaviour unless they ask for the pad.
  `DemoFreePlayHost` asks for it, because starting parked is the point of this plan for the one
  scene that matters.
- **No thruster changes.** Plan 010 S1 already gave `SimpleThruster`/`PoweredPhysics` a per-step
  thrust-direction override wired to the player's own attitude controls
  (`_controls.Forward` → `thrustDirectionOverride`). Headless needs `SimpleThruster`'s
  `aimRadialOut` because it has no interactive pilot; this scene has one, so the fix is a correct
  *initial* attitude, not a special-cased thrust direction.
- **Reuse S5's exaggeration shape for the pad, don't invent a second LOD scheme.** The platform
  gets a screen-size floor built the same way `VesselDisplay.DisplayScaleUniform` already does for
  craft, hidden at full-System zoom exactly like craft already are.
- **S6 (true close-up Factor) is still out of scope.** The pad and the craft will both still be
  specks at extreme close-up zoom; that gap is tracked separately (see `010`'s own status) and
  this plan does not attempt it.

## Solution

### 1. A body-fixed pad position, real or fallback

`CraftSpawn.ToSurface` and `CraftSpawn.SurfacePhysicsState` take an explicit body-fixed position
instead of assuming `+X`. `DemoFreePlaySession` resolves which position to pass: when the loaded
catalogue is the stock one, plan 007's `BodyFixedFrame` (latitude, longitude, radius) → Cartesian
conversion turns `LaunchPadLevel1`'s coordinate (§ Decisions) — plus whatever
`BodyElevationSampler` reports for the home body at that latitude/longitude, plus the pad's own
24.835 m height above the plateau — into the actual spawn point; otherwise (demo catalogue) it
falls back to today's `+X` toy point. One pad concept, two coordinate sources.

### 2. Pad-spawn support in the sim session, seeded eagerly

`DemoFreePlaySession.Create` gains an explicit opt-in to spawn the primary vessel with
`CraftSpawn.ToSurface` at the position from §1. Unlike a coasting orbit vessel, the pad vessel's
`FlightSession` is built as a **physics-mode session from the moment of creation** — from
`CraftSpawn.SurfacePhysicsState`'s true `r = R+clearance, v = 0` state — the same eager sequencing
`tools/Headless`'s `--surface --physics` path already uses, and for the same reason: a lazy seed
that waits for the first `StepPowered` call would leave the vessel on rails in the meantime, and
`AdvanceRails` would treat `ToSurface`'s bookkeeping elements as a real (fast, near-surface)
circular orbit and move the vessel accordingly (§ Problem). Every later re-entry into physics
after this first session ends (an SOI change, a rails handoff after coast) is unaffected and
keeps using today's `FromRails` path — this only changes how the *very first* session is built.

### 3. A pad-aware initial attitude

`SeedAttitude`'s zero-velocity branch needs a real direction when the seed state is a parked pad
vessel: the radial-outward direction at the pad's body-fixed position from §1, not `Quat.Identity`.
This only changes behaviour for the new pad-spawn path — every existing orbit-spawn caller keeps
seeding from actual velocity as today, since a real orbital velocity is never exactly zero.

### 4. `DemoFreePlayHost` asks for a pad spawn

A new inspector toggle selects pad-spawn mode for the FreePlay scene and threads it through to
`DemoFreePlaySession.Create`. On for FreePlay by default — starting on the pad is the experience
this plan is building.

### 5. A visible platform

A new small Unity script creates a simple box primitive at the same body-fixed position from §1 —
"a square sticking out of the ground," sized and sunk into the ground so it visibly sits there
rather than floating above or vanishing into it. Positioned through `DisplayScale` exactly the way
`PlaceholderRenderer`/`VesselDisplay` already position craft (Factor + Y↔Z), and given the same
kind of screen-size floor `VesselDisplay.DisplayScaleUniform` already computes for craft, so it
stays findable at SOI-tier zoom and disappears at full-System zoom like craft already do. One
static platform, not a scenery system — no VAB, no runway, no other buildings; the real KSC
building geometry (`17` §1 notes it's scene-baked Unity meshes, not `.mu` parts) is not something
this plan loads or reproduces.

### 6. Wire it into the generated scene

`SceneBuilder.BuildFreePlayScene()` creates the new platform component alongside the existing
renderers — scenes here are code-generated and never hand-edited (`unity/README.md`).

### 7. TWR and a "reached space" indicator on the overlay

Fuel is unlimited right now (`DemoFreePlayHost` sets `Session.UnlimitedPropellant = true`) — Δv
budgeting is explicitly deferred, not this plan's concern. What matters for judging a launch by
eye is thrust-to-weight, which the overlay doesn't show today. `DebugOverlay` gains a TWR readout:
current thrust (the session's thruster's `ThrustForceNewtons` scaled by the current throttle —
what's actually happening right now, not the full-throttle capability figure the VAB would show)
divided by current weight (`inventory.TotalMass × local gravitational acceleration`, the same
`μ/r²` the sim's own gravity model already uses). Needs one small addition to
`DemoFreePlaySession`: expose the thruster (or its thrust force) so `DebugOverlay` can read it —
it's private today.

The overlay's existing `alt {altM:F2} m` is already altitude above the body's equatorial radius —
exactly the datum the original game's own 70 km space boundary is measured from. Add a label that
flips on past that threshold (a named constant, not a magic number sprinkled at the call site).
No atmosphere model exists yet (`docs/00-project-plan.md` §3.3), so there's no physical
distinction on either side of that line today — the label is a readable milestone marker, not a
claim that drag or heating turns on at 70 km. Use a fixed constant now; a later plan can source it
per-body once atmosphere data (`16-atmosphere-data.md`) is actually wired into `sim/Aero`.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `sim/Vessel/CraftSpawn.cs` | Modify | `ToSurface`/`SurfacePhysicsState` take an explicit body-fixed position instead of assuming `+X` |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Pad-spawn opt-in on `Create`; resolves real vs. fallback pad position; builds an eager physics-mode `FlightSession` from the true pad state at creation (not lazily, not via `FromRails`); pad-aware `SeedAttitude` |
| `tests/Periapsis.Sim.Tests/DemoFreePlaySessionFlightTests.cs` | Modify | New cases: pad spawn starts at `v ≈ 0` and stays there before any throttle input; a burn raises altitude; existing orbit-spawn cases unaffected |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Modify | Inspector toggle for pad spawn, threaded into `Session = DemoFreePlaySession.Create(...)` |
| `unity/Assets/Periapsis/Scripts/LaunchPad.cs` (new) | New | The platform primitive: `DisplayScale`-positioned box at the resolved pad position, screen-size floor, System-tier cull |
| `unity/Assets/Periapsis/Editor/SceneBuilder.cs` | Modify | Instantiate the new platform component in `BuildFreePlayScene()` |
| `unity/Assets/Periapsis/Scripts/DebugOverlay.cs` | Modify | TWR readout (current thrust ÷ current weight); "reached space" label past the 70 km altitude constant |

## Implementation Order

1. `CraftSpawn` generalised to an explicit body-fixed position, plus the real-vs-fallback
   resolution and eager physics-mode seeding in `DemoFreePlaySession`, with sim tests. This is the
   part a unit test can actually prove; get it right with no Unity in the loop first.
2. `LaunchPad.cs` — the platform primitive and its `DisplayScale` positioning/exaggeration.
3. `DemoFreePlayHost` toggle + `SceneBuilder` wiring, tying the two together in the generated
   scene.
4. Manual flight: from the pad, throttle up, pitch through a gravity turn, confirm a stable orbit
   using plan 010's existing overlay and orbit line — the actual "successful flight," not a new
   mechanic.

## Verification

### Sim tests (automatable, no Unity)

- Pad spawn's initial `PhysicsState` has `|v| ≈ 0` (not the fictional circular-orbit speed a
  naive `FromRails` seed would have produced).
- Stepping several frames at zero throttle right after a pad spawn leaves the vessel essentially
  where it started — proving the eager physics seed, not a rails orbit, is what's running.
- A burn from the pad raises altitude/SMA the same way plan 010's existing throttle tests already
  check for an orbit spawn — same physics, different starting state.
- Existing orbit-spawn tests (`DemoFreePlaySessionFlightTests`) are unaffected — pad spawn is
  additive, not a default change.

### Manual / visual (Unity Editor — per this project's stated limits on delegating visual
verification)

1. Press Play: the craft appears parked on the platform, not floating, not already moving.
2. Throttle up (`Z` / Shift): the craft lifts off the pad and climbs — no sideways slew from a
   wrong initial attitude.
3. Pitch through a gravity turn using plan 010's controls; watch the orbit line reshape live as
   the trajectory changes from suborbital to orbital (plan 010 §S9).
4. Reach a stable orbit: altitude stops climbing/falling once circularised, overlay speed matches
   a circular orbit at that altitude.
5. The platform is visible near the body at SOI-tier zoom and disappears at full-System zoom, same
   as craft already do.
6. TWR reads sensibly at rest (throttle 0 → TWR 0) and while burning (throttle up → TWR rises;
   full throttle at liftoff should read a value the pilot can sanity-check against the demo
   craft's known engine/mass figures).
7. The "reached space" label appears once altitude crosses 70 km and not before.
8. Regression: an orbit-spawn session (pad toggle off) behaves exactly as it does on `main` today.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| The demo craft's thrust-to-weight may not be enough to lift off at all. | Low | Fuel is unlimited (`Session.UnlimitedPropellant`) so Δv is explicitly not a concern for this plan — tuning fuel budget is deferred to later. §7's TWR readout makes a TWR-too-low problem immediately visible and diagnosable rather than a mysterious "it won't lift off," which is the point of adding it now. |
| A wrong initial attitude still points somewhere other than "up" (sign error in the radial-outward direction, or a frame mismatch with `DisplayScale`'s Y↔Z convention). | Medium | Same class of bug plan 007 flagged for its own body-fixed frame work ("a sign error here silently teleports..."); check the very first frame in the Editor before touching throttle. |
| Platform box looks wrong — floating above the ground or buried invisibly, depending on exact size vs. the composed pad height/elevation. | Low | Cosmetic; tune the box's vertical offset once observed in the Editor, same as plan 007's "adjust the constant once observed" precedent. |
| The pad longitude's east-axis assumption (`17` §7.3, `[P]`) is wrong — the real pad sits at the *west* mirror of the composed longitude. | Low | Cosmetic for this plan's acceptance bar (a craft placed correctly relative to the space centre's own site direction still "launches from the pad" either way); worth a follow-up behavioural observation (`17` §7.3's own suggested fix) rather than blocking here. |
| Elevation at the pad's lat/lon depends on `BodyElevationSampler`, whose absolute scale is already documented as a known underestimate (plan 006 §4) — the platform may sit slightly low relative to where the real pad would be. | Low | Inherited, not introduced; same caveat plan 007 already accepted for its character work. |

## Future Enhancements

1. **Settle the pad's compass direction** via the behavioural observation `17` §7.3 itself
   proposes (place a vessel at the pad and one other facility, read the in-game lat/lon readout,
   check against `17` §5.3) — turns the `[P]` longitude into `[C]`. A format-docs workshop task,
   not this repo's.
2. **Body rotation.** The pad's fixed point ignores planetary spin, same simplification
   `CraftSpawn.ToSurface` and plan 007's `BodyFixedFrame` both already accept for their first
   milestone.
3. **Persist "on the pad" state** across saves — out of scope; today's `FLIGHTSTATE` save path
   doesn't distinguish it either.
4. **Other launch sites** — `17` also decodes the secondary complex and the airfield's own spawn
   markers (§7.4); this plan only uses the primary pad.
5. **S6 close-up Factor (the craft/pad go solid black up close).** Confirmed again during this
   plan's Editor testing, not a regression introduced here — this is the gap plan 010 already
   named and left open: `DisplayScale.Factor` never gets raised for a close-focused craft, so its
   mesh renders at true scale × `1e-6` (a near-zero Unity scale), which is a textbook cause of
   normal/shading precision collapsing to black. Needs its own plan (raising `Factor` near a
   focused craft/pad and culling other bodies by span, per plan 010 §S6's original description).
6. **Landed-object camera orientation.** `SolarSystemCamera`'s orbit always uses a fixed world-up
   axis, correct for a body floating in space but wrong once focus is a *landed* vessel — "up"
   there should be the local radial-outward direction (away from the body's centre), the same
   idea plan 007's `SurfaceCameraFollow` already applies for the on-foot character, just never
   extended to the orbital camera for a landed-vessel focus. Discovered during this plan's Editor
   testing (orbiting a parked craft on the pad currently orbits around world-space "north," not
   "away from the ground"). Not attempted here — needs its own scoping pass, since it touches
   `SolarSystemCamera`'s orbit math shared with every other focus type (bodies, in-flight craft).
