# 091-air-intakes.md — Air intakes feed jet engines

**Status:** DONE (2026-10-09). Intakes gather air in the atmosphere, jets burn fuel by their own Isp and follow their
speed and density curves, and a plane on free gear can rotate for takeoff. The stock `Aeris 4A` takes off and climbs to
10 km. Deferred: engine spool-up, multi-mode engines (first mode only), and the lift magnitude (lift-off at ~200 m/s).
**Branch:** `091-air-intakes`
**Fixes:** known-bugs "Jet engines starve within seconds: intake air is never produced".

## Goal

A jet plane can take off, climb and cruise. Its intakes gather air while it moves through the atmosphere, the engines
burn that air with liquid fuel, and thrust fades as the air thins with altitude until the engines flame out. A jet
cannot reach space on air alone.

## Problem

**Measured (plan 089 review, 2026-10-09):** stock `Aeris 4A` on the runway at full throttle: 13 m/s² for 3.5 s, then
no thrust at 44.6 m/s. `DescribeEngineFeed`: mix `IntakeAir:0.89 + LiquidFuel:0.11`; `IntakeAir` 0.00/4.00.

**Cause.** Three gaps, all in the data the sim reads:

1. **Nothing produces intake air.** `ModuleResourceIntake` is not parsed anywhere (`grep` over `data/`, `sim/`:
   zero hits). The only `IntakeAir` is the few units the intake parts' `RESOURCE` blocks start with (0.5-5 per part),
   which the engines burn in seconds.
2. **`ignoreForIsp` is ignored.** Every air-breathing engine marks its `IntakeAir` propellant `ignoreForIsp = True`
   (7 of 7 modules, census below). `ActiveEngines.BuildThruster` takes `ṁ = F / (Isp · g₀)` as the flow of the whole
   mix, so for the turbofan (ratio 8:1, Isp 4000 s) only 1/9 of `ṁ` is liquid fuel. Reading the key as written,
   the Isp is the fuel's own and the air is extra: fuel `ṁ = F / (Isp · g₀)`, air = fuel units × ratio. Today jets
   burn ~9× too little fuel (Aeris 4A: a full-throttle endurance of ~7,600 s instead of ~850 s).
3. **Jet thrust ignores speed and air density.** `StockEngineSpec` does not read `velCurve`, `atmCurve`,
   `useVelCurve`, `useAtmCurve` or `atmChangeFlow`, present on 7 of 7 air-breathing modules. Thrust is the same at
   sea level and in vacuum, at rest and at Mach 4.

## Corpus census (new tool `analysis-tools/intakecensus.py`, run 2026-10-09)

Over 489 live `PART` nodes (76 deprecated):

- **`ModuleResourceIntake`: 12 live parts** (0 deprecated). Keys present on 12/12: `resourceName = IntakeAir`,
  `area` (0.001 … 0.03), `intakeSpeed` (5 … 75), `intakeTransformName = Intake`, `checkForOxygen = true`. A
  `machCurve` node on 11/12 (absent on `shockConeIntake`). `occludeNode = top` on 1/12 (`turboFanSize2`). Every one
  also carries an `IntakeAir` `RESOURCE` (0.5 … 5 units). Of the 12, **10** are in the catalogue the game loads
  (`Squad/Parts`); the other 2 are rotor engines in an expansion folder the catalogue does not read.
- **Engine modules burning `IntakeAir`: 7 live**, all `ModuleEnginesFX`, `EngineType = Turbine`, `useVelCurve =
  True`, `useAtmCurve = True`, `atmChangeFlow = True`, `IntakeAir` with `ignoreForIsp = True` and ratio 6 … 227,
  `LiquidFuel` ratio 1. `atmosphereCurve` has a single key (constant Isp, 3200 … 12600 s). `velCurve` keys run from
  0 to 2.1 … 6 on the x axis, `atmCurve` keys from 0 to 1.

## Solution

Labels per `04-specification-standard.md`. Everything about *how* the original turns these keys into numbers is
`[H]`: the corpus gives the keys and their values, not the formula. Each rule below is the simplest one consistent
with the data, isolated so a later measurement changes one function.

1. **Parse.** A data-layer `IntakeSpec` (`area`, `intakeSpeed`, `resourceName`, optional `machCurve`) from
   `ModuleResourceIntake`; `StockEngineSpec` gains `VelCurve`, `AtmCurve` (as the repo's float-curve type),
   `UseVelCurve`, `UseAtmCurve`, and a per-propellant `IgnoreForIsp`. Parser tests from cfg text, plus a corpus test:
   12/12 intakes and 7/7 air-breathing modules parse.
2. **Fuel flow `[P]`.** Propellants with `ignoreForIsp` are excluded from the Isp mass flow: the non-ignored
   propellants carry `ṁ = F / (Isp · g₀)` split by their own ratios; each ignored propellant is drawn at its volume
   ratio relative to them. `BuildPropellantMix` and the group mass flow follow. Rockets (no ignored propellant) are
   bit-for-bit unchanged.
3. **Jet thrust `[H]`.** Thrust (and with fixed Isp, flow) is scaled by `velCurve(Mach)` when `useVelCurve`, and by
   `atmCurve(ρ / ρ₀)` when `useAtmCurve`, where ρ₀ is the body's sea-level density. Mach uses the speed of sound from
   the atmosphere's temperature (`√(γ R T)`, γ = 1.4, R = 287 J/(kg·K)) when known, else 340 m/s. Applied per thruster
   group in the powered step.
4. **Intake air `[H]`.** Each step, before the powered step, every intake part adds
   `K · area · ρ · (airspeed + intakeSpeed) · machCurve(Mach) · dt` units of air to its own `IntakeAir` tank,
   capped at the tank's capacity, where airspeed is the surface-relative speed and ρ the local density (0 outside the
   atmosphere). `K` is one named constant, calibrated (below) and labelled `[H]`. Orientation and angle of attack
   are ignored (documented simplification). Mirror the electrical generation pattern (`StepElectrical`).
5. **Feed scope.** `IntakeAir` is `ALL_VESSEL` (`09` §… `[C, 10 of 10]` flow-mode row). Engines may draw it from any
   intake on the vessel, not only their feed section.

**Calibrating `K` `[H]`.** The stock `Aeris 4A` (measured live, `ListParts`) has 2 × `turboFanEngine` (130 kN, Isp
4000 s, `IntakeAir` ratio 8) and 2 × `shockConeIntake` (`area` 0.0075, `intakeSpeed` 5, no `machCurve`). With rule 2,
its full-throttle demand is 2 × 8 × 130,000 / (4000 · 9.80665) / 5 kg per unit = **10.6 units/s**. At rest at sea level
(ρ = 1.225) rule 4 supplies K × 2 × 0.0075 × 1.225 × 5 = **0.0919 K units/s**. `K` is the smallest round value that
feeds the stock plane standing still on the runway: **K = 120** (supply 11.0 units/s). At 100 m/s the same intakes give
~21× demand. Because `atmCurve` scales demand down with density, the altitude ceiling comes mostly from thrust fading,
and starvation only where supply falls faster than demand. Record the measured ceiling in the outcome. Any later
observation of the original replaces `K` and the formula.

**Oxygen.** `checkForOxygen = true` on 12/12 intakes. If the body data carries an oxygen flag, an intake produces
nothing in an atmosphere without oxygen; if it does not, say so and treat every atmosphere as breathable `[H]`.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `docs/analysis-tools/intakecensus.py` | New | The census above |
| `data/Parts/IntakeSpec.cs` (or beside `StockEngineSpec`) | New | `ModuleResourceIntake` parse |
| `sim/Craft/StockEngineSpec.cs`, `DemoEngineModule.cs` | Modify | curves, `ignoreForIsp` |
| `sim/Craft/ActiveEngines.cs` | Modify | flow with ignored propellants; air from the whole vessel |
| `sim/Physics/PoweredPhysics.cs` | Modify | per-group thrust scale from the curves |
| `sim/Resources/IntakeAir.cs` (new) | New | per-step production |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | snapshot of intakes; produce before the powered step |
| `tests/…/AirIntake091Tests.cs` | New | Below |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | `DescribeIntakes`, a climb report |
| `docs/09-simulation-core.md` | Modify | the intake/jet rules with labels |

## Implementation Order (one commit each)

1. Census tool + parsers + corpus parse test.
2. `ignoreForIsp` fuel flow; jet curves on thrust.
3. Intake production + feed scope; calibrate `K`.
4. Harness; live takeoff and climb; docs.

## Verification

- Unit: parse 12/12 intakes, 7/7 jet modules (corpus, skipped without an install). A rocket engine's mix and `ṁ` are
  unchanged. A turbofan at full throttle burns fuel at `F/(Isp·g₀)` and air at 8× that in units.
- Unit: thrust scale = `velCurve(M) · atmCurve(ρ/ρ₀)`, checked at the curve's own keys (independent truth: the cfg
  numbers). Zero density → zero thrust for a jet with `useAtmCurve`.
- Unit: production is zero in vacuum and at zero density; proportional to area; capped at capacity.
- Session: an air-breathing fixture on the runway at full throttle keeps thrust for 60 s (no starvation); placed at
  40 km it flames out.
- Live: `Aeris 4A`, runway, full throttle, `TakeoffReport` with a pitch-up above ~60 m/s: lifts off and climbs;
  a long climb reports where thrust falls to zero (record the altitude).

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| The production formula and `K` are guesses | High | `[H]` labels; one constant; calibrated against two stated checks; recorded for later observation |
| Curve x-axes (Mach; density ratio) are guesses | Medium | Ranges fit (velCurve to 6 for the scramjet-like RAPIER); labelled `[H]` |
| `ignoreForIsp` change shortens jet endurance ~9× | Medium | It is the reading the key states; record the before/after |
| Spool-up (`engineAccelerationSpeed`) not modelled | Low | Future item |

## Outcome

**Tests:** Sim 1723/1723 (32 new across `AirIntakeParse091Tests`, `AirIntakeFlow091Tests`, `AirIntake091Tests`,
`GearControl091Tests`), Data 692/692. Rockets are pinned bit-for-bit (exact equality on flow, Isp, thrust and mix).
Dropping `K` to 12 fails five production tests, so they measure it. The corpus test ran (not skipped): 12/12 intakes
over all of `GameData`, 7/7 air-breathing modules.

**Live (Unity, MCP), stock `Aeris 4A`, runway, stage, `ClimbReport(120, 15)` then `ClimbReport(420, 25)`:**

| Check | Before | After |
|---|---|---|
| Air at rest, engines off (`DescribeIntakes`) | 4.00 units, never refilled | 2 × 5.48 units/s gathered (10.95), tanks full |
| Full throttle on the runway | thrust stops at 3.5 s, 44.6 m/s (`IntakeAir` 0/4) | 256 kN at 2 s, rising with speed (velCurve) to 369 kN at 200 m/s; supply 68 → 452 units/s vs demand 10 → 15 |
| Fuel burn at full throttle | 0.11 of a mix flow (~9× too little) | 6.5 kg/s LiquidFuel for 2 engines, `F/(Isp·g₀)` |
| Rotation on the runway | pitch input ignored (treated as rover throttle) | pitch rises from 0.8° to 15° between 100 and 160 m/s |
| Lift-off and climb | — | lifted off at ~200 m/s (22 s), 2.3 km at 120 s, Mach 0.87 |
| Long climb | — | 10.0 km reached; thrust ~270 kN and supply ~18× demand at the top |
| Vacuum | full thrust | zero thrust, no burn (session test) |

**Found during the live check (fixed, milestone 4).** A plane could not rotate. `UpdateGroundedAndWheeledClassification`
counted a vessel as drivable when any loaded wheel is motorized **or steerable**; a plane's nose gear steers, and drivable
dropped pitch and yaw from the control law (plan 039c: on a rover they are wheel throttle and steering). The control law
now drops them only while a **motorized** wheel is loaded (`IsRover`); a plane keeps nose-wheel steering and gains
pitch. The 039/068/069 rover tests pass unchanged.

**Not fixed, recorded in known-bugs:**

- Lift-off needs ~200 m/s, a very fast take-off for a light plane. This is the open lift-magnitude question
  (known-bugs "Lifting-surface lift scale", plan 049), not the engines.
- Above ~10 km the plane pitched up past the hold (to 75°, SAS on) and stalled into a nose-high descent. Aerodynamic, not
  thrust or air.
- With `K = 120` the stock plane's intakes stay ahead of demand as the air thins (supply and `atmCurve` demand both scale
  with density at low ρ), so its ceiling is set by `atmCurve` thrust fade and lift, not by starvation. That follows from
  the `[H]` model; an observation of the original would test it.
- Engine spool-up (`engineAccelerationSpeed`) is not modelled; multi-mode engines (RAPIER, afterburning turbojet) use
  their first engine module only.
