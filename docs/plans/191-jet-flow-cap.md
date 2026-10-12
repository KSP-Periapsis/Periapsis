# 191-jet-flow-cap.md — Jet thrust follows the engine's flow cap

**Status:** DONE (2026-10-12). `flowMultCap` soft cap and atmCurve input density/1.225; thrust matches the reference to 0.2 %.
**Branch:** `191-jet-flow-cap`
**Fixes:** known-bugs "Jet thrust ~2.2x at Mach 1 near sea level". Adds "Body (cube) drag about 2× the reference above Mach 1" and "Plane top speed is set by intake air, unmeasured".
**Evidence:** `docs/observations/OBS-2026-10-12-reference-readings-reconstruction.md` §1 (`[P]`).

## Goal

The stock jets give the reference's thrust at every Mach, so the `Aeris 4A` stops running away to Mach 3.6 near the
ground.

## Problem

`sim/Resources/JetThrust.cs` scales thrust by `velCurve(Mach) · atmCurve(ρ/ρ₀,body)` with no limit. Reference, `Aeris 4A`
at 500 m (2 × `turboFanEngine`, maxThrust 130 kN):

| Mach | velCurve | atm·vel | after `flowMultCap` | thrust per engine |
|---|---|---|---|---|
| 0.9 | 2.1562 | 1.870 | 1.870 | 243,094 N |
| 1.1 | 2.6348 | 2.285 | 2.133 | 277,298 |
| 1.5 | 3.4998 | 3.035 | 2.411 | 313,457 |
| 2.0 | 4.6422 | 4.026 | 2.672 | 347,416 |
| 2.5 | 5.4080 | 4.690 | 2.804 | 364,548 |

atmCurve reads 0.8673 at input 0.8641 = density (1.0585) × 0.8163, i.e. **density / 1.225 kg/m³**, not a ratio to the
body's own sea level. Thrust = maxThrust × capped multiplier, to 1 N in every row. Near Mach 1 Periapsis already
agrees (the "2.2x" title described the uncapped product, not an error there). Above it, Periapsis keeps the uncapped
product (4.69 at Mach 2.5 against 2.80), which drives the runaway (plan 177: 1,185 kN at Mach 2.8).

## Solution

1. **Data.** `StockEngineSpec` reads `flowMultCap` (4 engine modules carry it, census `census-keys-by-path.txt`); absent =
   no cap.
2. **Cap `[P]`.** With multiplier `x = vel·atm` and cap `C`: `y = x` for `x ≤ C`, else
   `y = C + a·ln(1 + (x − C)/b)` with `a = 0.40·C`, `b = 0.775·C` (= 0.80 and 1.55 at C = 2). Fitted to the four capped
   rows; residuals ≤ 0.003. No key in the configs sets the shape, so the constants are a fit, labelled as such. Their
   scaling with C is a choice: only C = 2 was measured. The cap applies to thrust and to flow alike, since
   `JetThrust.Scale` feeds both.
3. **atmCurve input `[P]`.** Density / 1.225 kg/m³ (a named constant), not density over the body's sea-level density.
   The home body is unchanged to within its sea-level density; other bodies change.
4. Readouts (`JetReadout`, harness `DescribeEngines`) show the cap when it binds.

## Verification

- Unit: `turboFanEngine`'s shipped curves through the real spec parse, at the five rows' Mach and density: velCurve
  and atmCurve match the table to 4 decimals (independent of the cap), and thrust per engine is within 0.2 % of the
  table. Below the cap the scale is unchanged. An engine without `flowMultCap` is uncapped.
- Live: `FlightPathClimbReport(240, 12, 8, 30)` at full throttle (no speed hold). Record top Mach and altitude against
  plan 177's Mach 3.63 at 2.66 km. Also `DescribeEngines` thrust at about Mach 1.1, 500 m: ~277 kN per engine.

## Risk

| Concern | Impact | Mitigation |
|---|---|---|
| Fit shape wrong away from the four points | Medium | `[P]`; the request for a denser sweep goes in known-bugs |
| RAPIER and others carry different caps | Low | Same formula scaled by C; noted |

## Outcome

- Unit (`JetFlowCap191Tests`, shipped `turboFanEngine` cfg): thrust per engine 243,094 / 277,559 / 313,204 / 346,944 /
  364,660 N against the table's 243,094 / 277,298 / 313,457 / 347,416 / 364,548 (≤ 0.14 %). velCurve and the uncapped
  product match to 4 decimals. Suite: Data 745, Sim 2118.
- Live: `DescribeEngines` at 881 m/s, 500 m: "jet scale 2.899 (capped from 5.221)", 376.9 kN per engine (the
  reference has 364.5 kN at 881.7 m/s; air temperature differs). `FlightPathClimbReport(150, 12, 8, 30)` at full throttle:
  thrust 688 kN at Mach 2.17, 706 kN at Mach 2.79 (plan 177 uncapped: 1,030 / 1,185 kN). The plane still reaches Mach
  3.29 at 3.46 km and tumbles at q 448 kPa, crashing at 98 s.
- Why it still runs away: with gear up our drag is already **higher** than the reference (wing drag +5–6 %, cube drag
  1.3× below Mach 1 and ~2.1× above, new entry), and the reference's own forces leave thrust above drag to ~1,416 m/s.
  The limiter must be intake air, which neither side has measured (new entry).
- Harness: `AeroNetAt(speedsCsv, aoasCsv)` generalises `AeroNetCases` (which now calls it). Gear must be retracted
  (`DeployAll(false, "SmallGearBay")`) for a gear-up comparison: with it down, transonic cube drag doubles.
