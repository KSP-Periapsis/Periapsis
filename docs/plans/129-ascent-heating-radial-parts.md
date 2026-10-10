# 129-ascent-heating-radial-parts.md — Why a stock rocket's batteries burn on the way up

**Status:** DONE (2026-10-10). No defect: the battery heats as designed under plan 070's [H] recovery blend. Budget
recorded; the blend is the open decision.
**Branch:** `129-ascent-heating-radial-parts`
**Investigates:** known-bugs "Stock rocket loses radial batteries to ascent heating" (plan 128).

## Goal

Explain, from the model's own terms, why the stock `Kerbal X`'s two radial Z-400 batteries pass 1200 K at 38.4 km and
1,093 m/s on an ordinary ascent. Then fix the defect if there is one, or record the heat budget if it is the [H]
scale.

## Problem

Plan 070's model, per part: convective heating toward a recovery temperature over the exposed (windward,
de-occluded) drag-cube area; radiation; conduction along the assembly tree; capacity = mass × designed specific heat
× `thermalMassModifier`.

A Z-400 battery is light (0.02 t in the catalogue) and mounted radially, so a small capacity meets a forward face that
no stacked part shields. Possible defects to rule out before touching any scale:
- the exposed area is wrong for radial parts (cube orientation, occlusion by the tank it sits on);
- conduction to the parent tank is missing or weak (a radial attachment may not be linked);
- the mass used is wrong (dry vs wet; resources);
- the recovery temperature at Mach ~3.5 is too high for the 070 blend;
- the part's `maxTemp` or skin keys are read wrong.

## Solution

1. **Instrument.** A harness `HeatBudget(string partNameFragment)` for the current flight state and the matching part:
   - recovery temperature, convective coefficient and exposed area;
   - the convective, radiative and conductive heat flows (W), each conduction link with its partner and conductance;
   - capacity (J/K), mass used, temperature and limit.

   The ascent report gains the hottest part's name, temperature and exposed area per row.
2. **Measure** at the plan 128 condition: the `Kerbal X` ascent with the 15° kick. Run to ~35 km, then
   `HeatBudget("battery")` and the same for the parent tank and the pod.
3. **Judge each term** against the part data (mass, cube, attachment) and plan 070's tuned cases. Fix a defect with a
   test. If the terms are all as designed, record the budget in known-bugs and leave the [H] scale for a reference
   measurement.

## Verification

- If fixed: the plan 128 `Kerbal X` 15° ascent keeps its batteries, and plan 070's re-entry cases still pass
  (`ReentryRun`: the shield-first capsule survives; the unshielded stack still burns).
- Either way: the measured budget in the outcome.

## Outcome

- **Instrument.** `ThermalBudget` (session, read-only, from the same snapshot the step builds) and harness
  `HeatBudget(fragment)`; the `AscentToOrbitReport` rows name the hottest part. 3 corpus-guarded tests in
  `AscentHeatBudget129Tests`. `dotnet test`: Data 715, Sim 1974.
- **Budget**, `ksp_r_largeBatteryPack` at 38.4 km and 1,090 m/s. The sim test and the live harness agree:

  | Term | Value |
  |---|---|
  | Mass, capacity | 20 kg, 16,000 J/K (20 × 800 × 1.0) |
  | Exposed area | 0.164 m² of 1.366 m² |
  | Mach, recovery temperature | 3.31, 2,221–2,234 K (flow total temperature 865 K) |
  | h | 4,390–4,535 W/m²K |
  | Convective in | ~1.4 MW |
  | Radiation | ~0 |
  | Conduction to the parent `Rockomax16.BW` (link present, 240 W/K) | −0.4 to −10 kW |
  | Time to the 1200 K limit at that flow | ~17 s |

- **Verdict.** The mass, link, area and keys are as designed. The recovery temperature does it: 070's [H] blend
  moves toward the `Physics.cfg` shock temperature over Mach 2–5. At the stagnation temperature (865 K) the battery
  would stay under its limit.
- **Not changed.** Changing the blend or its Mach band is a heating-model decision that must re-check plan 070's
  re-entry cases. The known-bugs entry carries the budget.
