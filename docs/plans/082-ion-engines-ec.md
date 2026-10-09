# 082-ion-engines-ec.md — Ion engines burn xenon and electric charge

**Status:** DONE (2026-10-09). The stock ion probe flies on xenon and EC, stops when the battery is flat and restarts on charge. The "halving overnight" report was the sweep's reset. Deferred: throttle-down on short supply (Future 1).
**Branch:** `082-ion-engines-ec`
**Fixes:** known-bugs "The stock ion probe craft fails to spawn" and the plan 076 deferred item "ion engines on
EC". Settles "EC readout halves overnight with no draw" (a harness artefact, to be confirmed live).

## Goal

The stock ion probe launches. Its engine pushes, burns xenon, and draws electric charge while it runs. When the
batteries run flat it stops, and it starts again once panels have recharged them. The EC readouts show the draw.

## Problem

**Spawn crash.** `DemoEngineModule.BuildPropellantMix` turns stock `PROPELLANT` ratios into mass fractions by
density. `ElectricCharge` has density 0, so it gets fraction 0, and the `SimpleThruster` mix constructor throws
"Mass fraction must be positive". The session never gets a flight. `ActiveEngines.BuildThruster` builds the same
mix, so it would throw too.

**No EC path.** Even with a positive fraction, nothing would draw EC. `ResourceInventory.DrainMix` skips density-0
entries, and `Drain` excludes the pool-only EC tanks. EC is owned by `ElectricalSystem.StepPool`.

**Corpus (this branch, throwaway census via `KspCorpus`).** Exactly one engine has an EC propellant: `ionEngine`.
It has max thrust 2,000 N, Isp 4,200 s vacuum / 100 s sea level, and `ElectricCharge` ratio 1.8 with `XenonGas`
ratio 0.1 (0.1 kg/unit). No other engine has a zero-density propellant.

## Solution

Propellant ratios are per unit of resource, as for every stock engine. For a mass flow ṁ, resource *i* is drawn
at `ṁ · ratioᵢ / Σⱼ(ratioⱼ · densityⱼ)` units per second. That one formula serves both kinds:

- a zero-density resource contributes no mass;
- EC per kilogram of propellant is `ratio_EC / Σ(ratio · density)`, which is 180 EC/kg for the ion engine.

At full thrust ṁ = 2000 / (4200 · 9.80665) = 0.04856 kg/s, so **0.486 xenon/s and 8.74 EC/s**.

**A. Mass mix without EC; EC per kilogram beside it.**
- `BuildPropellantMix` leaves zero-density propellants out of the mass mix, renormalising over the rest. If every
  propellant has zero density, it falls back to the highest ratio as today.
- A new `DemoEngineModule` helper returns the EC units per kg of propellant mass for an engine's propellants, 0
  when none.
- `SimpleThruster` gains an optional EC-per-kg value, 0 by default. Every constructor and existing caller stays
  valid.
- `ActiveEngines` sets it on the group thruster as `Σ(ṁᵢ · ecPerKgᵢ) / Σ ṁᵢ` over the group's engines.
  `TryCreateStockThruster` sets it the same way.

**B. EC draw follows thrust.** `EcPoolSnapshot` gains an electric-engine list beside the alternators: part id and
EC/s at full thrust with no limiter, `ṁ_full · ecPerKg`. `StepPool` adds `rate × thrust fraction` to the draw for
each engine in `engineThrustFractions` (the burning engines, throttle × limiter). `drawSuspended` zeroes it like any
draw. The readouts (HUD, Resources tool, `DescribeEc`) show it through the existing draw total.

**C. No charge, no thrust.**
- A thruster group whose thruster needs EC is not live while the vessel's pool holds no EC above epsilon. This
  goes in the single liveness check that both `ActiveEngines.LiveGroups` and the powered step use for "feed
  section dry", so thrust and the burning set agree.
- The EC step runs after the physics step and empties the pool. The next step then sees an empty pool and the
  engine stops.
- **Overshoot accepted:** at most one step of draw past empty, clamped by `StepPool`.
- Recharging makes the group live again with no player action, as stock does.

**D. Part info.** The engine section of the part window shows the EC draw at full thrust ("8.74 EC/s"), from
the same helper.

**E. Harness.**
- `EcSunSweep` prints the pool **before** any reset and marks resets, so its output cannot read as "halving".
- New `IonBurnReport(seconds)` runs on a flight with an EC engine and returns xenon used, EC used (net of
  generation, generation reported separately), Δv, mean EC/s and thrust. It then empties the pool
  (`SetChargeFraction(0)`), steps one second, and reports thrust and the burning engines.
- If no harness call places the ion probe in orbit, `PlaceInCircularOrbit` is used. Check how it handles a
  freshly launched craft.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `sim/Craft/DemoEngineModule.cs` | Modify | Mix without zero-density propellants; EC-per-kg helper; `TryCreateStockThruster` |
| `sim/Resources/SimpleThruster.cs` | Modify | Optional EC per kg |
| `sim/Craft/ActiveEngines.cs` | Modify | Group thruster EC per kg; liveness needs EC |
| `sim/Resources/EcPoolSnapshot.cs`, `sim/Resources/ElectricalSystem.cs` | Modify | Electric engines in the snapshot; draw in `StepPool` |
| `sim/Physics/PoweredPhysics.cs` / `sim/Resources/ResourceInventory.cs` | Modify (only if the liveness check lives there) | EC requirement in the dry check |
| `sim/Presentation/DemoFreePlaySession.PartInfo.cs` | Modify | EC line in the engine section |
| tests: `PropellantMixTests`, `ElectricalSystem076Tests`, `ActiveEnginesTests` (+ new ion test file) | Modify/New | See Verification |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | `EcSunSweep` reporting, `IonBurnReport` |
| `docs/plans/known-bugs.md`, `docs/22-electrical-part-data.md` | Modify | Close entries; record the ratio rule |

## Implementation Order

1. A (mix + EC per kg + thruster) with unit tests; the spawn crash goes away.
2. B (snapshot + StepPool draw) with unit tests.
3. C (liveness) with a session-level test: an ion craft in orbit thrusts with EC, stops at empty, restarts after
   charge is added.
4. D and E. `dotnet test`, `sync-plugins.ps1`, Unity compile.

## Verification

**Unit / session (headless):**

| Check | Expected |
|---|---|
| `BuildPropellantMix` for the ion engine | XenonGas fraction 1.0, no EC entry, no throw |
| EC per kg, ion engine | 180 (±1e-9) |
| `StepPool` with one electric engine at fraction 1, 1 s | draw 8.74 EC/s (±0.01) |
| Same at fraction 0.5 (throttle × limiter) | 4.37 EC/s |
| Clamp-held or not burning | 0 |
| Session: stock-like ion craft in orbit, full throttle 10 s | thrust ≈ 2,000 N, xenon ≈ 4.86 units, EC ≈ 87.4 minus generation |
| Pool at 0 | engine not in the burning set; thrust 0; xenon not drawn |
| Pool refilled | burns again |
| Every stock craft with a chemical engine | unchanged mix (existing tests) |

**Live (reviewer, harness):** launch the stock "Ion-Powered Space Probe" (it crashed before). Place it in orbit,
`IonBurnReport(10)`, and check the EC flat-battery stop. `DescribeEc` across a night on the `EcSunSweep` craft, to
settle the "halving" entry. The part window on the ion engine shows the EC line.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Group thrusters share one mix (existing approximation): an ion engine grouped with a chemical one | Low | Stock craft never mix them in one feed group; EC per kg is mass-flow weighted |
| One step of EC overshoot | Low | Clamped at 0 by `StepPool`; next step stops |
| Liveness change affects chemical engines | Medium | Only groups with EC per kg > 0 are touched; full suite |

## Future Enhancements

1. Per-engine throttle-down when EC supply is short, instead of on/off.
2. Other zero-density propellants (none in the install today).

## Outcome (2026-10-09)

Implemented by a delegated model, then reviewed live on the stock "Ion-Powered Space Probe" in a 100 km orbit
(`PlaceInCircularOrbit`, stage, `IonBurnReport(10)`). Launches went into the active game's saves.

| Check | Expected | Measured |
|---|---|---|
| Probe spawns | (threw before) | spawns; 210 EC, 2 RTGs 1.5 EC/s |
| 10 s at full throttle: xenon | 4.86 units | 4.856 |
| EC draw | 8.74/s + 0.02 core | 8.76/s (gross 87.60) |
| Thrust from Δv | 2000 N | 1998.6 N |
| Battery flat, RTG only, 1 s | ~17% duty | 8 of 50 steps, 0.078 xenon (before the review fix: 25 of 50, 0.243) |
| Part window | EC line | "2000 N max, active, 8.74 EC/s at full thrust" |
| `EcSunSweep`, Kerbal X in orbit | no loss in shadow | full every chunk, each reset marked |

**Found and fixed in review:**
- **Free thrust on scraps of charge.** The pool is billed after the physics step, so a group that was "live"
  above epsilon burned a full step while paying 0.03 EC of the 0.175 it cost. The probe ran at 50% duty on 17% of
  the power. Each step the session now stamps every EC group with its step cost
  (`ThrusterGroup.EcRequiredForStep`), and the group burns only when the pool covers it. Test
  `GroupNeedingEc_IsNotLive_UntilThePoolCoversTheStepCost`.
- **The harness did not compile.** Raw newlines inside four string literals. The Editor console showed no errors
  while running the stale assembly. The positive check (calling `IonBurnReport`) caught it, and the offline
  compile project gave the errors.

**Tests:** Data 692/692, Sim 1613/1613 (+13 in `IonEngine082Tests`).
