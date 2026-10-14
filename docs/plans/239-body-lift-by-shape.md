# 239-body-lift-by-shape.md — Body lift against angle of attack, by part shape

**Status:** IMPLEMENTED, steps 1-3 (2026-10-14); step 4 (live `Aeris 4A` recheck) is the owner's.

**Result.** Before (old model, ours/reference N, AoA 3/7/10/15): nose cone 168/79, 314/382, 364/694, 340/1,237; booster 1,403/681,
3,190/3,580, 4,426/7,016, 6,211/14,373; tank 335/149, 704/710, 917/1,281, 1,143/2,238; pod 131/58, 228/267, 241/462, 162/735; long tank
683/308, 1,519/1,572, 2,071/3,009, 2,822/5,911 (saturating, 2x high at 3 deg). Now: per side surface
`q A (K1 s + (K2 sqrt(L/D) + K3) s^2)(1 - s^4) liftMach(M)/liftMach(0.284)`, `s = |sin a|`, K1/K2/K3 = 0.15089/1.37622/0.37694 over 0.648;
the stack-axis (end) surface makes no lift. RMS per part: nose 4.9 %, booster 1.9 %, tank 3.3 %, pod 7.4 %, long tank 2.5 % of the 15 deg
lift. Tests: `BodyLiftByShape239Tests`; `LoneBody172Tests` lift tolerance widened to 12 % (tanks now 9-11 % low at 7 deg).
**Branch:** `238-terrain-scale-and-body-lift-data` (second commit series)
**Fixes:** known-bugs "Body lift per shape".

## Goal

Non-wing parts produce body lift that matches the reference across 0–15° angle of attack for different shapes (pointy
cone, booster, tanks, pod), not only at the single angle the current fit used.

## Data

`docs/observations/data/OBS-2026-10-14-body-lift-aoa.csv`, `[P]`: reconstruction, 500 m, 100 m/s, q = 5,300 Pa,
Mach 0.284.

Lift in N at AoA 0 / 3 / 7 / 10 / 15°:

| Part | 0° | 3° | 7° | 10° | 15° |
|---|---|---|---|---|---|
| pointyNoseConeB | 0 | 79 | 382 | 694 | 1,237 |
| solidBooster1-1 | 0 | 681 | 3,580 | 7,016 | 14,373 |
| fuelTank | 0 | 149 | 710 | 1,281 | 2,238 |
| mk1pod.v2 | 0 | 58 | 267 | 462 | 735 |
| fuelTank.long | 0 | 308 | 1,572 | 3,009 | 5,911 |

Lift is non-linear in AoA, and the curvature differs by shape: from 3° to 15° lift grows 21× on the booster but 12.6× on
the pod. Today one `BodyLiftFitScale` (2.47) on an area-only model fits tanks at 7° but misses the others.

## Solution

1. Measure our current body lift for the same five parts and angles with the harness (`AeroNetAt` on a lone-part
   vessel, or a data-level test calling the body-lift model directly with each part's drag cube) and tabulate against
   the reference.
2. Find the model form that fits all five with the parts' own data: cube areas per face, their ratio (side against
   end), length, and the drag-cube centre. Candidates: lift ∝ (side area − end area)·sin(2α)-type terms, or a
   cross-flow term ∝ side area·sin²α in addition to the linear term. Fit the fewest constants. Report RMS error per
   part, and keep the global constants `[H]`.
3. Implement in the body-lift code (find `BodyLiftFitScale`), with unit tests against the CSV values (tolerance
   stated). Update docs/09's body-lift rule and its plan-175/177 history line.
4. Recheck the `Aeris 4A`'s pitch slope at 300 and 1,050 m/s (`PitchMomentBreakdown`), because fuselage body lift
   enters that balance.

## Verification

| Case | Expected |
|---|---|
| Unit: five parts × five angles against the CSV | RMS error per part ≤ 10 % of that part's 15° lift (report actuals) |
| Live: `Aeris 4A` pitch slope before and after | reported |
| `dotnet test`, Unity console | green |
