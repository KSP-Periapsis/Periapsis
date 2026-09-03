# 021d-reaction-wheels-and-rcs.md — Real reaction-wheel and RCS torque, wired into the live session

**Status: PLAN.** Companion task doc: `docs/plans/021d-reaction-wheels-and-rcs-task.md`. Last of a
four-plan series (`021a`–`021d`) scoped together after testing `020`'s vessel-attitude work in Unity
surfaced several related gaps — see `021a-atmosphere-corotation.md`, `021b-live-lifting-surfaces.md`,
and `021c-part-shape-moment-of-inertia.md` for the others. **Depends on all three** — it is the
integration point that wires everything into the live Unity session at once, so implement it only
after `021a`, `021b`, and `021c` are merged. Follow-on to `019-atmosphere-and-drag.md` and
`020-vessel-attitude-dynamics.md`.

## Goal

Rotating a vessel in the actual game costs something real, and is limited by something real.
Confirmed by testing `020`'s work in Unity: today, holding Q/E (or W/A/S/D) spins any craft at an
identical, instant, mass-independent rate — the same "on rails" feeling regardless of what the craft
is built from, because reaction wheels and RCS, and `020`'s own real `AttitudeState`/`ControlTorque`
machinery, are not connected to the live session at all. This plan makes rotation authority come from
a craft's actual reaction wheels (free, capacity-limited) and RCS thrusters (propellant-draining,
using the same lever-arm torque calculation as everything else in this series), and wires the live
session onto real attitude dynamics — and, in the same pass, onto the real atmosphere and per-part
aero `021a`/`021b` (and `019`/`020` before them) already built but which the live session currently
never calls at all.

## Current state this plan builds on

- **This is what surfaced the whole series**: testing `020`'s vessel-attitude work, Q/E-driven
  rotation still feels instant and "on rails" — no sense of mass, no torque limit, no coupling to
  anything else. Reading `sim/Presentation/DemoFreePlaySession.cs` (the session `unity/Assets/
  Periapsis/Scripts/DemoFreePlayHost.cs` actually drives every frame) in full confirms it precisely,
  not just anecdotally:
  - `DemoFreePlaySession.Step` calls `FlightControls.Integrate(_controls, deltaTime)`
    unconditionally whenever not rails-only — the pure kinematic override path `FlightControls.
    Integrate`'s own doc comment names explicitly ("no mass, torque, or `AttitudeState` involved").
    `AttitudeState`/`FlightControls.ControlTorque` are never referenced anywhere in this file.
  - `DemoFreePlaySession.StepPowered`'s call into `FlightSession.AdvancePowered` passes only
    `throttle`, `atmosphere: null`, and `thrustDirectionOverride` — every attitude-dynamics parameter
    (`attitude`, `bodyFrameParts`, `dragCubesByPartName`, `vesselPhysics`, `momentOfInertia`,
    `controls`) is omitted, so the call always falls back to the pre-`020` `PoweredPhysics.Step` path.
  - **`atmosphere: null` means the live session also never uses `019`'s real atmosphere/drag at all**
    — confirmed by grepping this file for `atmosphere`/`Atmosphere`/`AeroProfile`: the one occurrence
    is that `null` literal. This is broader than the rotation gap alone: today, flying in the actual
    Unity scene experiences no drag, no lift, and no real attitude dynamics whatsoever — `019` and
    `020` exist and are fully tested, but only `tools/Headless` and the test suite ever exercise them
    live. `021a`/`021b`/`021c` would be similarly invisible in-game without also closing this gap.
- **`020`'s own Future Enhancements already named the missing piece**: "#2 Real per-thruster/RCS/
  gimbal torque instead of an idealized proportional control response" and "#3 Reaction wheels as an
  explicit torque source once parts carrying `ModuleReactionWheel`-like data are modeled." Neither
  exists yet — `FlightControls.ControlTorque`'s only input today is an arbitrary caller-supplied
  `gain` scalar, with no connection to any part data at all, which is exactly why simply switching
  `DemoFreePlaySession` onto the existing attitude-dynamics path wouldn't be enough on its own: every
  craft would still spin at the same arbitrary rate, just now routed through more machinery.

## Solution

Two new torque sources, then the wiring that finally makes them (and `021a`/`021b`/`021c`, and
`019`/`020`) reach the actual playable session:

- **Reaction wheels.** A new part-module reader (same shape as `021b`'s lifting-surface reader, and
  subject to the same discipline: implementer confirms the real module/key names against an actual
  command-pod or reaction-wheel part `.cfg` before writing the parser) sums, per axis, every
  reaction-wheel-carrying part's own torque capacity into one per-vessel total. Reaction wheels apply
  torque directly to the vessel with no lever arm (matching how the stock module itself works — this
  is a scalar sum, not a cross-product accumulation like aero or RCS), and cost no propellant.
  Electric-charge/power draw is a documented simplification left out of this plan (see Risk/Trade-offs
  and Future Enhancements) — reaction-wheel torque is available whenever the part is present, matching
  this project's existing posture toward secondary resource systems.
- **RCS.** A new part-module reader for RCS thruster parts (module/key names confirmed the same way:
  thrust force, propellant resource name — expected to be the same monopropellant-style resource this
  project's `ResourceInventory`/`SimpleThruster` machinery already drains for main engines). Torque
  from an RCS part uses the *same* lever-arm cross product `VesselAeroSampler` already uses for aero
  torque (CoM-relative position × thrust-direction force), an idealized per-part torque source rather
  than a per-nozzle transform-accurate one (real per-nozzle firing directions live in each part's
  `.mu` mesh transforms, not its `.cfg` — resolving that fully is named as a Future Enhancement, not
  this plan's job). RCS only contributes when a new player-toggleable "RCS enabled" state is on
  (`DemoFreePlayHost` gains a key binding for it, mirroring the original's own RCS toggle), and firing
  drains propellant from the vessel's `ResourceInventory` via the same `ResourceInventory.Drain`
  mechanic `PoweredPhysics`'s main-engine path already uses, proportional to torque actually produced.
  A vessel with no RCS parts, RCS toggled off, or no propellant left gets zero authority from this
  source — silently, not an error.
- **Combining sources.** Reaction-wheel and RCS torque (when RCS is enabled) both feed into the total
  control torque `AttitudeState.Integrate` receives, in place of `FlightControls.ControlTorque`'s
  current arbitrary `gain` scalar — the commanded-rate error converts to torque bounded by what the
  vessel's actual parts can provide, not an unconnected constant. The exact blending policy (reaction
  wheels always first, RCS only for whatever authority remains unmet, versus a simpler additive sum of
  both whenever both are available and enabled) is left to the implementer as a flagged open design
  choice (Risk/Trade-offs) — stock behaviour itself doesn't obviously prioritize one over the other
  either.
- **Wiring `DemoFreePlaySession`.** `Step` stops calling `FlightControls.Integrate` unconditionally
  and instead threads a real `AttitudeState` through `StepPowered`'s call into `AdvancePowered`,
  supplying: the vessel's CoM-rebased body-frame parts (`CraftAssembly`, already computed at spawn),
  its `MomentOfInertia` (`021c`'s enhanced version), the resolved drag-cube/lifting-surface joins
  (`021a`/`021b`), the new reaction-wheel/RCS torque sources, and real atmosphere (closing the
  `atmosphere: null` gap, so `021a`/`021b` become visible in the actual game, not only in
  `tools/Headless` and tests). This is the one point where everything this series (and `019`/`020`
  before it) built actually reaches the player.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Parts/ReactionWheelData.cs` | New | Parses each part's `MODULE` nodes for reaction-wheel torque capacity |
| `data/Parts/RcsData.cs` | New | Parses each part's `MODULE` nodes for RCS thrust/propellant/position data |
| `sim/Physics/FlightControls.cs` | Modify | `ControlTorque` takes real reaction-wheel/RCS capacity in place of an arbitrary gain |
| `sim/Physics/PoweredPhysics.cs` | Modify | RCS firing drains propellant via the existing `ResourceInventory.Drain` mechanic |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Stop using the kinematic `FlightControls.Integrate` override; thread real `AttitudeState`/atmosphere/torque through `StepPowered` |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Modify | New RCS-enabled toggle key binding |
| `tools/Headless/Program.cs` | Modify | Reaction-wheel/RCS torque telemetry for manual inspection |
| `tests/Periapsis.Sim.Tests/*` | New/Modify | Coverage per Verification below |
| `docs/09-simulation-core.md` | Modify | Record the reaction-wheel/RCS module key names and conventions actually confirmed against the corpus, in place, with reasoning |

## Implementation Order

**Do not start until `021a`, `021b`, and `021c` are merged** — this plan wires up all three at once.

1. Reaction-wheel and RCS readers first (corpus-validated the same way `021b`'s reader was).
2. `FlightControls.ControlTorque`'s real-capacity rewiring.
3. `DemoFreePlaySession`/`DemoFreePlayHost` last — this is the step that turns "works in Headless and
   tests" into "works when you actually fly it," so verify `021a`/`021b`/`021c` manually in Unity only
   after this step, not before.
4. Full regression pass, then spec correction (`docs/09-simulation-core.md`) recording the module
   shapes and conventions actually confirmed, per the project's provenance standard.

## Verification

**Functional tests**
- A reaction-wheel-only craft's commanded spin-up rate scales with its own reaction-wheel capacity and
  `MomentOfInertia` — a heavier or larger craft with the same reaction wheels spins up measurably
  slower, unlike today's mass-independent instant response. An RCS-only craft (no reaction wheels)
  produces no rotation when RCS is toggled off, produces bounded rotation and drains monopropellant
  when toggled on, and stops producing torque once propellant is exhausted. **The direct regression
  test for what surfaced this plan**: stepping `DemoFreePlaySession` with a sustained commanded roll
  rate no longer reaches that rate instantly regardless of craft — it ramps in, bounded by the craft's
  actual torque authority and inertia, matching what a player holding Q/E should feel for a specific,
  identifiable craft rather than an identical feel for every craft.

**Regression tests**
- A craft with neither reaction wheels nor RCS produces zero control torque (not a fallback gain) —
  an honest "you built it wrong" outcome, not a hidden default. Any pre-existing test/tool call that
  invokes `FlightControls.ControlTorque` with an explicit `gain` (bypassing real part data) keeps
  working if that call shape stays available alongside the new real-capacity path, for tests and
  `tools/Headless` that want to bypass real part data deliberately.

**Corpus-wide acceptance**
- The reaction-wheel and RCS readers report "N of `<total parts with a MODULE node>`" resolved,
  separately, for each module type.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| RCS torque uses an idealized single-point-per-part model, not real per-nozzle `.mu` transform positions/directions | Medium — a part with nozzles on opposite faces (common for RCS blocks) may get a less accurate lever arm/direction than the real part | Documented explicitly as this plan's simplification; per-nozzle transform data named as Future Enhancement, not guessed at silently |
| Reaction-wheel/RCS blending policy (priority order vs. simple additive sum) is an open design choice, not settled by stock data examined so far | Low — changes propellant consumption rate, not whether rotation works at all | Implementer picks one, documents the choice and reasoning in code, same discipline as other interim conventions in this series |
| Electric-charge/power draw for reaction wheels is ignored | Low — consistent with this project's existing simplified resource posture elsewhere | Documented explicitly as out of scope; named as a Future Enhancement |
| Wiring `DemoFreePlaySession` onto real atmosphere/attitude dynamics for the first time may surface behaviour issues (instability, tuning) that pure-`sim`-layer testing didn't catch, since this is the first time these systems run against live player input and a live render loop | Medium — this is genuinely the first live integration of `019`/`020`/`021a`/`021b`/`021c` | Task doc asks for manual in-Unity verification specifically after this plan, not assumed from `sim`-layer tests passing alone |

## Known defect, found 2026-09-03: RCS lever arms are in the wrong frame

**Not fixed.** Recorded here rather than repaired on the spot because RCS has not been exercised
yet, so nothing is known to depend on the current behaviour, and changing torque authority is not a
change to make blind. Whoever next touches RCS should start here.

`DemoFreePlaySession.BuildRcsThrusters` builds each thruster's lever arm as
`part.LocalPose.Position - centreOfMass`. `CraftAssemblyPart.LocalPose` is in the **assembly**
(hangar) frame, where a stack runs along `+Y`. `FlightControls.ControlTorque` works in the vessel
**body** frame, where the stack runs along `+Z`. The conversion between them exists and is unused
here: `CraftAssembly.AssemblyToBodyPosition` (`AssemblyToBodyBasis`, +90° about X).

The consequence is not a small inaccuracy. Per-axis RCS capacity is
`thrust × perpendicular distance from the axis`, i.e. `√(Y²+Z²)` for pitch, `√(X²+Z²)` for yaw and
`√(X²+Y²)` for roll. For a block mounted on the centreline the assembly arm is `(0, −L, 0)`:

| Arm | pitch | yaw | roll |
|---|---|---|---|
| assembly `(0, −L, 0)` — what the code uses | `L` | **0** | `L` |
| body `(0, 0, −L)` — correct | `L` | `L` | **0** |

So the axes are not merely mislabelled, they are swapped: a centreline block gets roll authority it
should not have and **no yaw authority at all**, and vice versa. Radially-mounted blocks (the common
case for `rcsBlockRV-105`) are less affected because their arms have a real `X` component, but their
pitch/roll split is still wrong.

**How it survived.** The identical defect was found and fixed in the *gimbal* mount join on
2026-09-03 (see `024`'s notes): it deleted yaw gimbal authority on every stack rocket. Both joins
were written from the same template, and both were covered by tests that construct mounts with
body-frame arms **by hand**, bypassing the join entirely — `ControlAuthorityTests` and
`GimbalAuthorityTests` alike. The maths they test is right; the frame conversion feeding it was
never under test. A fix here needs a test that goes through `BuildRcsThrusters`, not around it;
`GimbalMountBuildTests.CentrelineEngineMountHasBothPitchAndYawArm` is the shape to copy.

**Where it will bite first.** `023c` translates with RCS (`IJKL`+`HN`) and reads its authority, so
that plan should fix this before relying on the numbers.

## Future Enhancements (optional)

1. Real per-nozzle RCS firing directions/positions from each part's own `.mu` transform hierarchy,
   replacing this plan's single-point-per-part approximation.
2. Electric-charge/power constraints on reaction wheels (today: available whenever the part exists).
3. A considered, rather than implementer-picked, reaction-wheel/RCS blending policy, once behavioural
   observation of the original game clarifies how it actually prioritizes the two.
4. Real engine gimbal torque (`020`'s Future Enhancement 2's other half) — unaffected by this plan.

## Out of scope here

Real per-nozzle RCS transform data (stays a per-part approximation). Electric-charge/power constraints
on reaction wheels. Real engine gimbal torque. Control-surface deflection (`021b`). Any change to
gravity itself (see `021a`).
