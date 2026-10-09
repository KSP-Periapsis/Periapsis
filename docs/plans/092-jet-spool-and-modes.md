# 092-jet-spool-and-modes.md — Jet engines spool up, and two-mode engines switch modes

**Status:** DONE (2026-10-09). Jet engines spool at their declared rates; the afterburning turbojet and the RAPIER switch
modes by hand (part window) and automatically. Deferred: action groups for `ModeAction`, localised mode names.
**Branch:** `092-jet-spool-and-modes`
**Fixes:** known-bugs "Jet engines: no spool-up, and multi-mode engines use their first mode only".

## Goal

A jet engine takes time to reach the thrust the throttle asks for, and to wind down after it is cut: a big turbofan
takes many seconds, a small jet a few. The two engines with two modes work as two engines: the afterburning turbojet
can be switched between dry and afterburning, and the combined-cycle engine switches from air-breathing to its
closed-cycle rocket mode, by hand or automatically when the air-breathing mode runs out of thrust high up.

## Problem

`DemoEngineModule.TryParseStockEngine` (`sim/Craft/DemoEngineModule.cs`) returns the **first** `ModuleEngines` /
`ModuleEnginesFX` block of a part. Every thrust, flow, Δv, stage-icon and part-window figure goes through it (about
15 call sites: `ActiveEngines`, `PoweredPhysics` via groups, `DemoFreePlaySession`, `PartActions`, `StageIconKind`,
`PartInfo`). So:

- **`RAPIER`** only ever runs `AirBreathing`: above the altitude where its `atmCurve` reaches zero it gives nothing,
  and a combined-cycle spaceplane can never reach orbit.
- **`turboJet`** (afterburning) only ever runs `Dry` (85 vs 130 authored `maxThrust`).
- Jet thrust follows the throttle instantly. `engineAccelerationSpeed` / `engineDecelerationSpeed` are read nowhere.

## Corpus census (2026-10-09, `GameData` of the reference install, `.cfg` text only)

Measured with a scratch script that becomes `docs/analysis-tools/enginemodecensus.py` (Block 1). Denominators are over
active (uncommented) `MODULE` blocks.

| Measurement | Result |
|---|---|
| Parts with `MultiModeEngine` | **2**: `jetEngineAfterburning.cfg` (`turboJet`), `rapierEngine.cfg` (`RAPIER`). Each has exactly 2 engine modules, and their `engineID`s are exactly the module's `primaryEngineID` / `secondaryEngineID` (2/2) |
| `MultiModeEngine` keys | `name`, `primaryEngineID`, `secondaryEngineID`, `primaryEngineModeDisplayName`, `secondaryEngineModeDisplayName` (2/2); `carryOverThrottle = True`, `autoSwitchAvailable = False` on the turbojet only (1/2) |
| Display names | `#autoLOC_…` localisation keys (2/2), not text. Periapsis shows the `engineID` literal instead |
| Engine modules with `engineAccelerationSpeed` | **18**: 7 air-breathing (0.06-0.8), 11 solid boosters (8.0 or 10.0) |
| … with `engineDecelerationSpeed` | 7: the air-breathing ones only (0.25-0.8); the boosters have none |
| Saved state (`.craft`/`.sfs`, `MultiModeEngine`) | `runningPrimary = True` 19/19; `autoSwitch = True` 4, `False` 15; an `ACTIONS { ModeAction { actionGroup … } }` node |
| Stock craft using them | `RAPIER`: `Dove`; afterburning `turboJet`: `Ravenspear Mk1`, `Ravenspear Mk4`, `Thunderbird`, `Osprey`, `M3X Transport VTOL`, `Satellite Launcher` |

Values per module (accel / decel): turbojet `Dry` 0.5/0.5, `Wet` 0.8/0.8; `JetEngine` 0.12/0.5; `turboFanSize2`
0.06/0.25; `turboFanEngine` 0.2/0.4; `miniJetEngine` 0.12/0.5; `RAPIER` `AirBreathing` 0.2/0.35 (`ClosedCycle` none).

## Solution

### Modes `[C]` keys, `[H]` behaviour

- A part's **engine modes** are its engine modules in file order. Without `MultiModeEngine` it has one mode (today's
  behaviour, byte-for-byte). With it, the module whose `engineID` equals `primaryEngineID` is the primary mode and the
  one equal to `secondaryEngineID` the secondary; a missing ID match falls back to file order and is logged once.
- Mode-aware parsing: the existing "first engine module" parse becomes "the engine module of the selected mode", with
  the selection defaulting to the primary. Every thrust-bearing call site reads the **current** mode of that part
  instance; editor/catalogue call sites that have no vessel (stage icons, editor Δv) keep the primary mode.
- Per-vessel state **`EngineModes`** (part instance id → running secondary), sparse like `ThrustLimits` on
  `WorldVessel`: same split/merge/`KeepForParts` treatment in `World`, saved in flight saves beside thrust limits, and
  read at launch from the `.craft` `MultiModeEngine` module (`runningPrimary`, `autoSwitch`).
- Per-part **auto-switch**: on when the saved `autoSwitch` says so; default on for a part whose `MultiModeEngine`
  lacks `autoSwitchAvailable = False` `[H]` (the key only ever appears as `False`, which reads as "available unless
  said otherwise"). A part with `autoSwitchAvailable = False` never auto-switches.
- **Auto-switch rule `[H]`:** evaluated on powered physics steps with the engine active. Switch primary → secondary
  when the primary mode's jet thrust scale (`JetThrust` at the current Mach/density) falls below **0.05**, or its
  propellant mix is starved; switch back when the primary's scale rises above **0.15** (hysteresis, so it cannot
  flap at the boundary). Only between modes the vessel can actually feed.
- **Manual switch:** a part-window action "Mode: <engineID>" (toggle), and the same through `PartActions`
  (`ActionToggleEngineMode`). Switching does not change throttle (`carryOverThrottle = True` is the only value seen).

### Spool `[C]` keys, `[H]` behaviour

- Each active engine has an **output fraction** (0..1) that follows its target (throttle × thrust limit, 0 when
  shut down or unfed) as a first-order lag: the gap closes by `1 − exp(−rate · dt)` per step, `rate` =
  `engineAccelerationSpeed` when rising, `engineDecelerationSpeed` when falling. A missing key means instant in that
  direction (the boosters' missing deceleration is moot: they cannot throttle). `[H]`: that the keys are rates per
  second of a lag, rather than linear ramps, is chosen, not measured. Time constants: big turbofan 16.7 s up, a small
  jet ~8 s up.
- The output fraction replaces the throttle for that engine's thrust and flow. Spool state is transient and per vessel
  (not saved; a loaded flight starts at the target, so a quickload mid-flight does not cut the engines).
- A mode switch keeps the output fraction (one physical engine). A part with a new active mode spools with that
  mode's rates.
- **Throttle cut:** while the vessel stays on the physics path (atmospheric flight, landed), the engines wind down
  over their deceleration time. On rails nothing burns, so spool snaps to the target there. That a vessel with cut
  throttle in vacuum goes to rails at once is accepted: the only spooling engines are air-breathing.
- **Groups.** Thrust and flow are computed per thruster group (feed set). The group's **effective throttle** is the
  thrust-weighted mean of its engines' output fractions; `PoweredPhysics` takes an optional per-group effective
  throttle that replaces the vessel throttle for that group's thrust, flow and burn time. Without spool keys in a
  group the effective throttle equals the vessel throttle exactly, so rockets are unchanged.

### Readouts and harness

- Session: per-engine readout (part id, part name, mode, auto-switch, target, output fraction, current thrust).
- Harness: `DescribeEngines()`, `SetEngineMode(partQuery, secondary)`, `SetEngineAutoSwitch(partQuery, on)`,
  `SpoolReport(seconds, throttleFrom, throttleTo)` (steps the session and prints thrust vs time),
  and a `ClimbReport` column for each engine's mode so a RAPIER climb shows the switch.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `docs/analysis-tools/enginemodecensus.py` (+ output txt) | New | Census above, install root as argument |
| `docs/09-simulation-core.md` | Modify | Engine modes and spool rules with labels, next to the 091 jet table |
| `sim/Craft/StockEngineSpec.cs` | Modify | `EngineId`, `AccelerationRate`, `DecelerationRate` |
| `sim/Craft/EngineModes.cs` | New | Parse `MultiModeEngine`; list a part's modes; pick the spec for a mode |
| `sim/Craft/DemoEngineModule.cs` | Modify | Mode-aware `TryParseStockEngine` overload; old signature = primary |
| `sim/Craft/ActiveEngines.cs` | Modify | Thread `engineModes` through `BuildThruster`/`BuildThrusterGroups` like `thrustLimits`; group spool weights |
| `sim/Resources/EngineSpool.cs` | New | Output-fraction state and the lag update (pure, unit-tested) |
| `sim/Physics/PoweredPhysics.cs`, `sim/Physics/FlightSession.cs` | Modify | Optional per-group effective throttle |
| `sim/World/WorldVessel` / `World.cs` | Modify | `EngineModes` + `EngineAutoSwitch`, split/merge/keep |
| `sim/Save/FlightSave.cs`, `FlightVesselSnapshot.cs` | Modify | Save/load modes and auto-switch |
| `sim/Craft/CraftDeployStates.cs` | Modify | Read `runningPrimary`/`autoSwitch` from `.craft` |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Spool update per powered step, auto-switch, engine readout |
| `sim/Presentation/PartActions.cs` | Modify | Mode toggle action |
| `unity/.../PeriapsisHarness.cs` | Modify | New harness calls above |
| `tests/Periapsis.Sim.Tests/EngineModes092Tests.cs`, `EngineSpool092Tests.cs` | New | Unit + corpus tests |

## Implementation Order

1. **Milestone 1 — modes parse and census.** Census tool, `StockEngineSpec` additions, `EngineModes`, mode-aware
   parse. Corpus test: 2/2 multi-mode parts resolve both modes by ID; 18/18 accel keys parse.
2. **Milestone 2 — modes in flight.** `EngineModes` state through World, saves, craft load, groups, part action,
   auto-switch. Tests: the turbojet in `Wet` gives 130 kN authored thrust at static sea level, `Dry` 85; RAPIER in
   `ClosedCycle` gives thrust in vacuum; a split keeps each piece's modes; save/load round trip.
3. **Milestone 3 — spool.** `EngineSpool`, per-group effective throttle, session update. Tests: rockets unchanged
   (identical state after N steps with and without the feature path); turbofan from 0 to full reaches 63% of target
   thrust at 1/rate s (±5%); deceleration uses the other rate; boosters reach full thrust within 0.5 s.
4. **Milestone 4 — harness + live check.** Harness calls, then the live verification below.

## Verification

| Check | How | Expected |
|---|---|---|
| Spool-up | `Ravenspear Mk1` (or `Aeris 4A`) on the runway, `SpoolReport(20, 0, 1)` | thrust rises over seconds, not one step; 63% at ≈ 1/rate |
| Spool-down | `SpoolReport(10, 1, 0)` landed | thrust falls over ≈ 1/decel s |
| Afterburner | `SetEngineMode(turboJet, true)`, static thrust | thrust rises toward the `Wet` figure, fuel flow rises |
| RAPIER auto | `Dove`, `ClimbReport` to ≥ 25 km | mode readout flips to `ClosedCycle` once the air mode's scale < 0.05; thrust continues; oxidizer drains |
| Save/load | Quicksave in `Wet`, Quickload | mode is still `Wet` |
| Rockets | Kerbal X on the pad, existing `BurnReport` | unchanged from `main` |
| Unit tests | `dotnet test Periapsis.sln` | green, plus the new tests |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| ~15 call sites read the first engine module | Medium | Old signature stays = primary mode; only flight thrust paths take the mode map |
| Spool changes rocket behaviour via the boosters (rate 8-10) | Low | Boosters reach 99% within ~0.5 s; tests pin it; rocket groups without spool keys are untouched |
| Mixed-rate engines in one group get a thrust-weighted mean | Low | Stock craft group identical engines; noted as `[H]` |
| Auto-switch thresholds are invented | Medium | `[H]`, two constants in one place, with hysteresis |
| Throttle-cut spool-down skipped on rails | Low | Rails means no air-breathing flight anyway |

## Future Enhancements

1. Action groups (the saved `ModeAction` binding) once action groups exist.
2. Localised mode display names from the install's localisation tables.
3. Engine sound/FX following the output fraction.

## Outcome

Live (Unity, MCP, 2026-10-09), all through `PeriapsisHarness`:

| Check | Measured | Result |
|---|---|---|
| Spool-up, `Ravenspear Mk1` on the runway, `SpoolReport(12, 0, 1)` | turbojet `Dry` (rate 0.5) output 0.998 at 12 s; `JetEngine` (rate 0.12) 0.763 = 1 − e^−1.44; applied thrust 254.6 kN = sum of the engines | pass |
| Afterburner, `SetEngineMode("turboJet", true)` | `Wet` 126.6 kN per engine = 130 × jet scale 0.973; group thrust 380 kN; output kept across the switch | pass |
| Save/load | quicksave in `Wet`, toggle to `Dry`, quickload → `Wet`; a resumed burn starts at its target, not at 0 | pass |
| RAPIER auto-switch, `Dove` placed in an 80 km orbit, throttle up | `AirBreathing` → `ClosedCycle` on the first powered step; 180 kN in vacuum, LiquidFuel + Oxidizer | pass |
| Part window | RAPIER shows "Mode: ClosedCycle" and "Auto-switch: on" (capture `unity/Temp/captures/capture-092-rapier-window.png`) | pass |
| Rockets unchanged | bit-identity test over 200 steps (`EngineSpool092Tests`) | pass |

Not checked live: a RAPIER climbing out of the air on its own (the stock planes stall near 10 km, known-bugs; the
orbit placement tests the same switch). The part window's "Engine: x / y kN" line shows the nominal share at zero
throttle (pre-existing).
