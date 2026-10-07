# 076-electric-charge.md — Finish electric charge: real generation, real consumers, real consequences

**Status:** DONE (2026-10-07). Shipped: inventory-backed pool with stage-ordered draw/charge, panel geometry
(part +Z facing), sim-owned tracking, body shadow, sun distance, RTGs, uncrewed-core/SAS/radiator draw,
proportional wheel draw and sharing, thrust-scaled alternators, landed/orbital warp, unfocused-vessel catch-up.
Deferred (known-bugs "Plan 076 deferred"): HUD readout, part-window lines, presenter rendering the sim angle,
lights, ion engines, rover motors, fuel cells/drills/lab/hibernation toggles, tracking-angle save, benchmark.
Originally PLANNED 2026-10-07. Builds on plan 040 (pooled EC, `ElectricalSystem`), 072c (deploy gating of
panels), 074 (deploy animation, radiator tracking, `DeployAnimationPresenter`), 075 (part window, launch
settings). Companion task doc: `076-electric-charge-task.md`.

## Goal

Electric charge behaves like a resource the player has to plan around. Solar panels produce power according to
where they actually point, follow the sun when they track, and stop in a planet's shadow; RTGs produce steady
power; batteries and pods store it. Probe cores, reaction wheels, ion engines and lights draw it, and when it
runs out the player feels it: an unmanned craft loses control, wheels give no torque, an ion engine stops. The
charge level is visible on the HUD, correct after staging, docking and vessel switches, and keeps changing
through time warp.

## Problem

Plan 040 built the pooled buffer and plan 072c gated panels on deploy state, but almost everything around it is
a placeholder (`sim/Resources/ElectricalSystem.cs`, `DemoFreePlaySession.StepElectrical`):

| Area | Today | Why it matters |
|---|---|---|
| Panel direction | Every panel uses the vessel's body +Y as its normal (`BuildSolarGenerators`) | Output is unrelated to how panels are mounted; measured ~0.0001 EC/s on the pad (known-bugs) |
| Panel tracking | Generation ignores tracking; visually, deployable panels do not track at all (plan 074 left the pivot to the owner, docs/21 §6.1); radiators track in Unity only | Visual and generation can disagree, and the sim does not own the tracking state |
| Shadow | No body occlusion: panels generate on the night side | No day/night power cycle, the main thing batteries are for |
| Sun distance | Not modelled | Panels give the same power at every distance from the sun |
| Generators | Only panels; `EcGeneratorModuleType.Isotope` (RTG) exists but is never built | RTG craft have no power |
| Consumers | Only `ModuleLight`, always on; command modules, reaction wheels free (`ReactionWheelData` says so) | Nothing a player builds actually needs power |
| Ion engines | EC is a propellant, but EC tanks are `PoolOnly` and `ResourceInventory.BuildDrainOrder` skips them | An ion engine cannot draw EC through the normal propellant path (to confirm live) |
| Running out | `Step` reports depletion; nothing reads it | No consequence |
| State lifetime | `_ecState` is computed once at spawn (`ComputeInitialEcState`), primary vessel only, then written back over the inventory each step | Wrong capacity after staging/decoupling/docking/EVA; inventory edits (e.g. engine drain) are overwritten |
| Warp | `StepElectrical` runs only in the physics step | Charge freezes during rails warp |
| Display | No HUD readout (only the harness reads `EcState`) | The player cannot see the resource |

The keys behind several of these (sun-distance curve, generator rates, command/wheel draw, ion engine ratio)
are **not yet measured** in this repository. Specs come from the bytes (docs/04, docs/05), so Block A measures
them first.

## Solution

**Measure first (Block A).** A census tool in `docs/analysis-tools/` (corpus path as argument) over the part
configs reports, with denominators: `ModuleDeployableSolarPanel` keys and value distributions (in particular
`chargeRate`, `powerCurve`, `trackingSpeed`, `pivotName`, `raycastTransformName`, any alignment key);
`ModuleGenerator` blocks and their `INPUT_RESOURCE`/`OUTPUT_RESOURCE` (rates, `isAlwaysActive`); the nested
`RESOURCE { name = ElectricCharge }` draw on `ModuleCommand` and `ModuleReactionWheel`; `PROPELLANT` entries
naming `ElectricCharge` on engines (ratio); `ModuleLight` `resourceAmount`; `ModuleDataTransmitter` and
`ModuleActiveRadiator` EC keys (recorded, not modelled here); part `RESOURCE` nodes for `ElectricCharge`.
Results go in a new `docs/22-electrical-part-data.md` with confidence labels. **Gate:** report what will be
modelled and from which keys.

**Panel pivot (Block A, owner decision).** Plan 074 deferred which transform a deployable panel tracks with. Dump
each deployable panel's pivot candidates (the `breakName` targets, transforms named like "pivot") with
screenshots and ask the owner (memory: dump assets for visual ID). The answer goes into docs/21 §6.1 and
unblocks both visual tracking and generation.

**Charge order follows stages, reversed for charging (Block B; owner, 2026-10-07).** The resource definition
declares `STAGE_PRIORITY_FLOW` for `ElectricCharge` (docs/09 §1.6), and the owner's test in the original
(`docs/observations/OBS-2026-10-07-ec-charge-order.md`) shows charging fills the soonest-dropped stage first,
which wastes charge on parts about to be thrown away. The project:
- **draws** in stage-priority order: soonest-dropped stage first (use up what will be discarded);
- **charges** in the reverse order: the stage kept longest fills first;
- within one stage, spreads draw and charge across that stage's EC tanks in proportion to capacity.

**Performance is a requirement, not a polish step** (owner: resource drain is a known hog in the original). The
design keeps the per-step cost independent of how many consumers and tanks a craft has:
- **Precompute on structure change only** (spawn, staging, decouple, dock, undock, EVA, part loss): the EC tanks
  grouped into stage buckets in drain order (each bucket: its tank indices and total capacity), the summed rate of
  every *constant* producer and consumer, and compact arrays of the *variable* ones (panels, wheels, rover
  motors, alternators, toggled modules). Nothing in the per-step path re-scans parts or catalogue modules.
- **One net number per step:** constant sum plus the variable terms, then apply the net once. Draw walks the
  buckets front to back, charge walks them back to front; both stop at the first bucket that absorbs the
  remainder, so a step touches one or two buckets, not every tank.
- **Allocation-free stepping:** no lists, LINQ or dictionaries created per step; reuse buffers.
- **Tank amounts written only for touched buckets.** Within a bucket every tank holds the same fraction of its
  capacity, so a bucket is updated by one fraction.
- **Budget:** on a synthetic 1,000-part craft with 200 EC tanks across 20 stages, 100 panels and 100 constant
  consumers, the EC step costs under 0.05 ms and allocates 0 bytes (measured in a benchmark test and in the
  profiler via the harness).

**The inventory is the EC state (Block B).** Drop the separate long-lived `_ecState`. Each step, the pool
is read from the vessel's own EC tanks (sum of amounts and capacities), stepped, and written back. Batteries and
pods already carry `RESOURCE ElectricCharge` nodes, so capacity follows staging, decoupling, docking and EVA
automatically, and works for any vessel, not only the primary one. `BatteryData` capacity summing becomes
redundant (keep the reader only if Block A shows a battery key the RESOURCE node does not carry).

**Generation from geometry (Block B).**
- Each panel's normal comes from its part pose in the vessel (assembly pose → body frame) times a part-local
  facing axis. Static panels use it directly. Tracking panels get a **sim-owned tracking angle** per part
  instance about the pivot axis, rate-limited by `trackingSpeed` (or an [H] default), stored with the other
  per-part flight state and saved with it. Output is `chargeRate` × cos(normal, sun), clamped at 0.
- The part-local tracking axis and facing axis are one convention shared by sim and Unity; the
  presenter renders the sim's tracking angle instead of computing its own, so what you see is what generates.
  Radiators use the same tracking state (no EC effect).
- **Shadow:** the sun is blocked when the vessel-to-sun ray passes through any body sphere (spheres, not
  terrain). **Distance:** scale by the measured `powerCurve` against distance from the sun if Block A confirms
  it, else inverse-square from the home body's orbit [H].
- **RTG:** `ModuleGenerator` outputs with `ElectricCharge` produce at their rate whenever present (and
  `isAlwaysActive` per Block A). Generators with inputs (fuel cells) are recorded but not modelled here.

**Consumers and consequences (Block C).**
- Uncrewed command parts draw their measured rate continuously (crewed parts carry no draw, docs/22 §3.1);
  lights draw while on, and get an on/off part action (default as saved in the craft, else off) in the shared
  part window.
- **Reaction wheels and rover wheel motors draw in proportion to use** (owner, 2026-10-07): wheel draw = rate ×
  the largest of the pitch/yaw/roll torque demands as a fraction of full torque; rover motor draw = rate × the
  drive command's magnitude. Both are zero when idle (rover motors carry `idleDrain = 0.0` on 5 of 5,
  docs/22 §3.5). The scaling itself is `[H]`.
- Ion engines draw EC through the propellant path: the drain-order rule lets engine propellant reach the pooled
  EC tanks (the `PoolOnly` exclusion was meant to stop *other* paths double-counting, not engines).
- **When the pool is empty (owner confirmed 2026-10-07):** reaction wheels give no torque; rover motors give no
  drive torque; a vessel with no crewed command
  part and every probe core unpowered has no attitude control input, SAS off and throttle locked at its last
  value [H — the original's exact rule is behavioural, not in the configs]; ion engines produce no thrust (the
  propellant is missing); lights go dark. Crewed craft keep manual control (RCS, gimbal) without power.
- A step nets generation against draw first (above); when the pool cannot cover the draw, every consumer gets
  the same fraction of its demand, so a half-empty tick does not starve one consumer and feed another.

**Warp (Block D).** EC advances on rails for the primary vessel: integrate net rate over the warp step in
sub-steps short enough to catch shadow entry/exit ([H] cap, public tunable), with tracking panels assumed
on target. Unfocused vessels are Block E.

**Display (Block D).** A minimal EC readout beside the existing fuel bar in the flight HUD (charge / capacity,
net rate, a "no power" state), kit-built and deliberately small: plan 077's tool rail moves it into the Resources
tool and its rail badge. Plus a generation line ("Generating 2.4 EC/s") on panel and RTG part windows through
the shared `PartWindowView` model.

**Other EC components (Block F).** The rest of what docs/22 records, as plain constant producers or consumers
that the player switches on and off from the part window (state saved per part):
- **Fuel cells** (`ModuleResourceConverter` with `OUTPUT_RESOURCE ElectricCharge`): while on, consume their
  `INPUT_RESOURCE` ratios and produce EC at their output ratio; stop when an input runs dry, and, where
  `AutoShutdown`/`FillAmount` say so, when the pool is full.
- **Active radiators** (`ModuleActiveRadiator`): constant draw at the nested rate while active.
- **Drills and ISRU** (`ModuleResourceHarvester`, EC-input converters): constant EC draw while running. Their
  ore/fuel conversion is **not** modelled here (there is no ore system yet); they are pure EC consumers until one
  exists.
- **Engine alternators** (`ModuleAlternator` on 25 engines, docs/22 §4): running engines produce EC at their
  rate scaled linearly by thrust fraction (owner, measured in the original 2026-10-07; was `[H]`), the mirror of
  the proportional draw rule. No toggle; on whenever the
  engine burns.
- **SAS module** (`avionicsNoseCone`, `ModuleSAS`): constant 0.03 EC/s, like an uncrewed command part.
- **Research lab** (`ModuleScienceConverter`, `powerRequirement = 5`, docs/22 §3.6): constant 5 EC/s while
  research is switched on. The research itself (data → science) and the lab's 10 EC experiment-reset charge
  wait for a science system; until then the lab is a switchable EC consumer.
- **Data transmitters:** `packetResourceCost` per packet only matters while transmitting science, which does
  not exist yet; recorded, no draw.
- **Probe-core hibernation** (`hasHibernation`, `hibernationMultiplier` on 14 and 8 of 30): a hibernate part
  action multiplies the core's draw (and disables its control) — cheap to add with the same toggle mechanism.
- Unfocused vessels (Block E) count these the same way: an active fuel cell or radiator keeps running.

**Unfocused vessels (Block E).** Every vessel that is not being flown keeps its own EC, so a probe left in
orbit is charged (or flat) when the player comes back to it.
- Each vessel carries the universal time its EC was last advanced. Unfocused vessels are advanced lazily: when
  the player switches to them, when they come into physics range, before a save, and at a coarse periodic
  catch-up during warp so the tracking station and map are not stale.
- Catch-up integrates net rate (generation − continuous draw) over the elapsed time along the vessel's rails
  orbit, in sub-steps that resolve shadow entry and exit (same sub-step rule as Block D). Attitude is held on
  rails, so fixed panels use the stored attitude and tracking panels are assumed on target. Landed vessels use
  the body's rotation for the sun angle.
- Only continuous consumers count while unfocused (command modules, reaction-wheel idle draw if Block A shows
  one, lights left on). Nothing burns or steers on rails, so ion engines and control draw nothing.
- The result is clamped to the pool, and an unfocused vessel that hits empty stays empty until generation
  returns; it gets the Block C consequences the moment it is focused while empty.
- Cost stays bounded: catch-up runs per vessel only on those triggers, and skips vessels with no generators and
  no consumers.

Rejected: a terrain-accurate shadow (spheres are enough at orbital scale); per-tank flow beyond stage buckets
(equal fraction within a stage is enough and keeps the step cheap).

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `docs/analysis-tools/ecmodulecensus.*` | New | Block A census (corpus path argument) |
| `docs/22-electrical-part-data.md`, `docs/README.md` | New / Modify | Measured EC keys with labels |
| `docs/21-part-animation.md` | Modify | §6.1 panel pivot answer |
| `data/Parts/SolarPanelData.cs` | Modify | Measured keys (curve, tracking speed, pivot); fix inverted `isTracking` (known-bugs) |
| `data/Parts/` new EC readers (generator, command/wheel draw) | New/Modify | From Block A keys only |
| `sim/Resources/ElectricalSystem.cs` | Modify | Geometry, tracking, shadow, distance, generators, proportional consumers |
| `sim/Resources/` panel tracking state | New | Per-instance tracking angle, rate-limited |
| `sim/Resources/ResourceInventory.cs` | Modify | Engine propellant may drain pooled EC |
| `sim/Presentation/DemoFreePlaySession.cs` (+ partials) | Modify | Inventory-backed pool, consequences, warp integration, lights action |
| `sim/Save/FlightSave.cs` | Modify | Tracking angles, light state and per-vessel EC last-advanced time saved |
| `sim/World/` vessel entry (+ session vessel switch / physics range) | Modify | Per-vessel last-advanced time; catch-up triggers (Block E) |
| `sim/Presentation/PartActions.cs` | Modify | Light on/off action |
| `unity/Assets/Periapsis/Scripts/DeployAnimationPresenter.cs` | Modify | Render sim tracking angle; panel pivot |
| `unity/Assets/Periapsis/Scripts/FlightHud.cs` | Modify | Minimal EC readout beside the fuel bar (replaced by plan 077) |
| `unity/Assets/Periapsis/Scripts/Parts/PartActionWindows.cs` | Modify | Generation / draw info lines |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | EC scenarios and readouts |
| tests (`Periapsis.Sim.Tests`, `Periapsis.Data.Tests`) | New/Modify | See Verification |

## Implementation Order

1. Block A: census + docs/22; panel pivot dump. **Gate: report keys and get the owner's pivot choice.**
2. Block B: inventory-backed pool; panel geometry and sim-owned tracking; shadow; distance; RTG.
3. Block C: consumers (command, wheels, lights, ion engines) and empty-pool consequences.
4. Block D: rails warp integration; minimal HUD EC readout; part-window info lines; presenter renders sim tracking.
5. Block E: per-vessel last-advanced time; catch-up on switch / physics range / save / periodic warp tick.
6. Block F: other EC components — engine alternators, SAS module, fuel cells, active radiators, drills/ISRU and
   the research lab (EC only), probe hibernation; part
   actions and saved state.
7. Live verification, known-bugs and plan status.

## Verification

- **Census:** keys and distributions with denominators, reproducible run.
- **Unit (sim):**
  - a panel facing the sun gives `chargeRate`, edge-on gives 0, behind gives 0; mounting rotation changes it;
  - a tracking panel converges to the sun at its rate and then generates `chargeRate` × the best reachable cosine;
  - shadow: a vessel behind a body sphere generates 0; beside it, full;
  - distance curve against the measured values;
  - RTG generates at its rate with no sun;
  - capacity follows the inventory after a decouple removes a battery;
  - consumers share a short pool proportionally; empty pool zeroes wheel torque, rover drive and ion thrust;
  - wheel and rover-motor draw scale with torque/drive demand and are 0 when idle;
  - a fuel cell turns fuel into EC at its ratios and stops when a tank runs dry; radiators/drills draw while on;
    hibernation multiplies a core's draw;
  - warp sub-stepping matches fine stepping across a shadow boundary within tolerance;
  - charge order: draw empties the soonest-dropped stage first; charging fills the longest-kept stage first;
    within a stage all tanks hold the same fraction;
  - performance: the synthetic huge-craft benchmark stays under 0.05 ms per EC step with 0 bytes allocated;
  - an unfocused vessel's catch-up over N orbits equals stepping it while focused, within tolerance;
  - catch-up saves and loads (last-advanced time round-trips).
- **Live (harness + MCP):**
  - pad craft with panels: generation changes with the hour (sun angle) and is 0 at night;
  - in orbit: charge falls in shadow and recovers in sunlight over one orbit, at physics speed and in warp;
  - probe-core craft drained to 0 loses control; recharges and regains it;
  - ion engine burns while EC lasts, then stops;
  - HUD readout and part-window lines match the harness numbers; panels visibly track the sun;
  - leave a panelled probe in orbit and a drained probe in shadow, warp several orbits, switch to each: charge
    matches the catch-up prediction; a flat unmanned probe has no control until it recharges.
- **Regression:** plan 040/072c EC tests, 074 deploy/tracking tests, flight saves round-trip, stock craft launch.

### Outcome (2026-10-07)

Checked live in Unity via `PeriapsisHarness` (`DescribeEc`, `EcSunSweep`, `PlaceInCircularOrbit`,
`TraceOrbit`): stage-ordered drain on a stock lander craft; capacity through 7 stagings (950 → 150, no
errors); pad day/night sweep in warp (0 at night, up to 0.338 EC/s by day); tracking panels turning 178° at
2°/s (24.4 → 48.8 EC/s); wheel draw 0.45 EC/s at full pitch, ~0.05 holding, 0 on rails; alternator 0 / 1.5 /
3 / 6 EC/s at throttle 0 / 25 / 50 / 100 %; 100 km orbit shadow cycle (~36 % shadow vs 33 % predicted, 0 EC/s
in shadow). Not checked live: unfocused catch-up after switching vessels, save/load of EC, control loss on an
empty probe, ion engines (stock ion probe crashes at spawn, known-bugs) — these have unit tests only, or none.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Panel axes or pivot guessed wrong | Medium | Owner picks the pivot; axes [H] until screenshots and the generation readout agree |
| "Out of power" rule is behavioural, not in data | Medium | Owner confirms the rule in the plan review; constants public and [H] |
| Removing `_ecState` touches tests and the harness that read it | Low | Keep `EcState` as a computed view of the inventory |
| Warp sub-steps cost at high warp | Low | Sub-step only when panels exist and the vessel nears a shadow boundary; cap tunable |
| EC stepping cost on huge craft | High | Precomputed buckets and constant sums, one net per step, allocation-free; benchmark budget in Verification |
| Drain rule change lets other paths touch EC | Low | Only engine propellant drain is allowed; test it |
| Catch-up drift vs. focused stepping | Medium | Same sub-step integrator for both; equivalence test over many orbits |
| Many unfocused vessels at high warp | Low | Lazy triggers, skip vessels without EC parts, coarse periodic tick |

## Future Enhancements

1. Data transmission draw (once science transmission exists).
2. Ore/fuel conversion for drills and ISRU (once an ore system exists); lab research output and the lab's
   per-reset EC charge (once a science system exists).
3. Draw of robotics parts and rotating docking ports (once those mechanisms exist); deployed surface
   science's own power-unit budget (docs/22 §4).
4. Editor EC balance readout (generation vs. draw per stage, in sun and in shadow).
