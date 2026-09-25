# 047-rocket-performance-parity.md — A simple rocket should fly as far as the reference says it does

## Goal

A three-part stack (crew pod, long tank, one liquid engine) launched straight up at full throttle
should burn for about as long, and reach about the same speed and altitude, as it does in the
reference game. The assembly-building readout should show the same TWR and Δv the reference shows
for that craft, give or take rounding.

---

## Problem

### Observed symptom

Craft: `launch.craft` (pod `mk1pod_v2`, tank `fuelTank_long`, engine `liquidEngine2_v2`), straight
up, full throttle, pad launch.

| | Reference | Periapsis |
|---|---|---|
| Editor TWR | 2.54 (sea level) | "5.42" and "4.24 SL" |
| Editor Δv | 2204 m/s | 22830 m/s |
| Burn time | ~58 s | engine out at 8–9 km |
| End state | ~45 km, ~1950 m/s | ~400 m/s |

Stock numbers for the craft: dry 2.84 t (0.84 + 0.5 + 1.5), propellant 4.0 t (360 LiquidFuel +
440 Oxidizer at 0.005 t/unit), wet 6.84 t. Engine 215 kN vacuum / ~168 kN sea level, Isp 320 s
vacuum / 250 s sea level, total mass flow ≈ 68.5 kg/s → 4000 / 68.5 ≈ **58 s** burn.

### Root cause 1 — the engine burns only one of its two propellants (flight)

`DemoEngineModule.TryCreateStockThruster` (`sim/Craft/DemoEngineModule.cs:235`) and
`ActiveEngines.BuildThruster` (`sim/Craft/ActiveEngines.cs:28`, via `FindHighestRatioPropellant`)
collapse a stock engine's `PROPELLANT` list to the **single highest-ratio entry** — Oxidizer (ratio
1.1) for this engine. `SimpleThruster` holds one `PropellantName`, and every drain path in
`PoweredPhysics` (`StepWithThruster`, `StepWithThrusterGroups`, `StepWithThrusterAttitude`) drains
the **whole** engine mass flow from that one resource.

Consequences for this craft:
- Oxidizer (2.2 t) is drained at the full 68.5 kg/s → flameout at ~32 s instead of 58 s.
- LiquidFuel (1.8 t) is never drained: it rides along as dead mass for the whole flight.
- Δv actually available ≈ 320·g0·ln(6.84/4.64) ≈ 1.2 km/s instead of ≈ 2.2–2.7 km/s.

The same single-name assumption is in `BurnEstimate` (`sim/Vessel/BurnEstimate.cs:59`), in
`ActiveEngines.LiveGroups` and stage status, in `DemoFreePlaySession`'s "out of fuel" checks
(`:665`, `:674`, `:1299`) and in the HUD fuel readout — all of them report on one resource.

### Root cause 2 — thrust and Isp are always vacuum values (flight)

`StockEngineSpec` already parses both ends of `atmosphereCurve`, but thrusters are built from
`VacuumIspSeconds` and `MaxThrustNewtons` only. Stock engines have **fixed mass flow**; thrust is
`Isp(p) · g0 · ṁ`, so at sea level this engine should make ~168 kN, not 215 kN. Periapsis currently
over-performs in the lower atmosphere. This partly masks root cause 1, and will become a visible
overshoot once root cause 1 is fixed — the two must be fixed together to judge the result.

### Root cause 3 — the editor readout (`ThrustHUD`) has a unit error and the same Isp shortcut

`unity/Assets/Periapsis/Scripts/VesselEditor/ThrustHUD.cs`:
- Propellant mass is computed in **kg** (densities loaded with `tonnesPerUnit: 1000`), dry mass
  in `MassFromEntries` falls back to `def.Mass * 1000` (kg) **but uses `e.Mass` as-is when the
  draft entry carries it** — the readout (5.42 vac TWR ⇒ wet ≈ 4.04 t; Δv 22830 ⇒ wet/dry ≈ 1440)
  fits dry ≈ 2.8 **kg**, i.e. `e.Mass` is in tonnes and is being added to kilograms. [P] — to be
  confirmed by printing `e.Mass` for this craft.
- The headline TWR is vacuum; the reference shows sea-level TWR at launch (2.54 ≈ 168 /
  (6.84 · 9.81)). "SL" in the readout means sea level.
- Δv uses vacuum Isp only; the reference headline for this craft (2204) is the sea-level-ish
  (atmospheric) figure. Show both, labelled.

### Unmeasured — drag

Even with root causes 1–2, the 400 m/s end speed is low for a ~32 s, 215 kN burn (≈ 900 m/s
ideal minus drag). Drag may also be too high. This plan does **not** assume it; it adds the
measurement (Block 1) and decides after Blocks 2–3 whether a drag follow-up is needed. If the
residual gap after the propellant/Isp fixes is > 10 %, record it in `known-bugs.md` with the
measured numbers and open plan 048 — do not tune drag inside this branch.

---

## Solution

### Decision 1 — a thruster carries a propellant mix, not a propellant name

`SimpleThruster` gains a list of propellants with their **mass fractions** (derived from each
`PROPELLANT` `ratio` × resource density, normalised to 1). The total mass flow stays one number;
each step drains `ṁ · fraction_i · dt` of each propellant, and the burn time available is the
minimum over propellants of `drainable_i / (ṁ · fraction_i)` (whichever runs out first starves the
engine — the reference behaviour). The single-name constructor stays as a one-entry mix so demo
content and existing tests keep working.

Stock `ratio` is a **volume (unit) ratio**, not a mass ratio — conversion to mass fractions needs
the resource densities, which the inventory already holds. Do not mix these up; for this engine
the unit ratio 0.9:1.1 is also the mass ratio only because both densities are equal.

Everything that currently asks "is there any `PropellantName` left" asks instead "can this
thruster still run" (all its propellants drainable > 0) via one helper on `ResourceInventory` or
`ActiveEngines`, so the call sites listed under root cause 1 all change the same way. Group
combining (`CombineGroups`, `BuildThruster` across engines) merges mixes by mass flow.

### Decision 2 — Isp follows ambient pressure, mass flow is fixed

The thruster keeps both Isp endpoints (or the full `atmosphereCurve` via the existing
`HermiteCurve`, preferred if the key set is small to plumb). Each powered step evaluates Isp at the
ambient static pressure (in atmospheres) from the atmosphere sample the step already takes, and
thrust = `Isp(p) · g0 · ṁ`. Vacuum (no atmosphere / above atmosphere top) gives the current
behaviour exactly, so orbital and headless-rails tests are unaffected.

### Decision 3 — the editor readout uses the same model

`ThrustHUD` computes mass in one unit (kg) throughout, shows **sea-level TWR as the headline** with
vacuum alongside, and shows Δv at sea level and in vacuum, using the same propellant-mix and
Isp-curve logic (call the sim helpers — do not re-derive in the HUD).

### Decision 4 — the acceptance test is a flight, not a unit test

Unit tests prove the drain arithmetic. The acceptance test flies this craft (see Verification).
To make that repeatable without the Editor, Headless learns to load parts and resource densities
from `--install` when `--craft` is given (today it errors "Parts file required"), so the launch can
be run as one command.

---

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `sim/Resources/SimpleThruster.cs` | Modify | Propellant mix + pressure-dependent Isp; single-name ctor kept |
| `sim/Craft/DemoEngineModule.cs` | Modify | Build mix + Isp curve from stock spec instead of highest-ratio name |
| `sim/Craft/StockEngineSpec.cs` | Modify (maybe) | Expose the curve keys if only endpoints are kept today |
| `sim/Craft/ActiveEngines.cs` | Modify | `BuildThruster`/groups/`LiveGroups`/stage status use the mix |
| `sim/Resources/ResourceInventory.cs` | Modify | Mix-aware drainable/burn-time/drain helper |
| `sim/Physics/PoweredPhysics.cs` | Modify | All three step paths drain the mix and use `Isp(p)` |
| `sim/Vessel/BurnEstimate.cs` | Modify | Burn estimates use the mix |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Fuel-out checks and fuel readout use the mix |
| `unity/Assets/Periapsis/Scripts/VesselEditor/ThrustHUD.cs` | Modify | Unit fix, SL headline, SL+vac Δv |
| `tools/Headless/Program.cs` | Modify | `--craft` + `--install` loads install parts/densities |
| `tests/…` | New/Modify | Drain-mix, Isp(p), HUD-math (if extracted to sim), ascent regression |
| `docs/plans/known-bugs.md` | Modify (conditional) | Residual drag gap, if any |
| `docs/00-project-plan.md` | Modify | Record result with numbers |

---

## Implementation Order

1. **Measure first.** Headless `--install` part loading; fly `launch.craft` pad-up full throttle
   with `--physics --surface --atmosphere --attitude --no-handoff`; record burn time, altitude and
   speed at flameout, apoapsis. This is the "before" row.
2. **Propellant mix.** `SimpleThruster` mix, inventory helper, `PoweredPhysics` drains,
   `DemoEngineModule`/`ActiveEngines` construction, all fuel-out/estimate call sites. Unit tests.
3. **Pressure-dependent Isp.** Curve on the thruster, evaluated per step from the atmosphere
   sample. Unit tests at p = 0, 1, and between.
4. **Re-fly** (step 1 command) and compare to the reference row. Decide on drag follow-up.
5. **Editor readout.** `ThrustHUD` unit fix, SL/vac TWR and Δv.
6. `dotnet test`, `unity/sync-plugins.ps1`, update `00-project-plan.md`.

---

## Verification

**Acceptance (flight, headless and in the Editor via `PeriapsisHarness.Launch("launch","pad")`):**

| Metric | Before | Target |
|---|---|---|
| Burn time | ~32 s (expected) | 58 s ± 2 s |
| LiquidFuel / Oxidizer at flameout | 360 / 0 | both ≈ 0 |
| Thrust at pad | 215 kN | ≈ 168 kN |
| Speed at flameout | ~400 m/s | within 10 % of reference, or drag gap filed |

**Editor readout for `launch.craft`:** TWR SL ≈ 2.5, Δv SL ≈ 2150–2200, Δv vac ≈ 2750.

**Unit tests:** two-propellant drain empties both in the ratio; starving one stops thrust;
unit-ratio → mass-fraction conversion with unequal densities; `Isp(0)` = vac, `Isp(1)` = SL;
single-propellant (demo) thrusters behave exactly as before.

**Regression:** full `dotnet test`; staging tests from 045/046 (per-section feed, radial
decouplers) — groups must still drop out when *either* propellant in their feed runs dry;
orbital burns (vacuum) unchanged.
