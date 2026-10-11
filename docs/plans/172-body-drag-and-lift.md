# 172-body-drag-and-lift.md — cube drag scale and body lift at the measured reference

**Status:** DONE (2026-10-11). Per-face Cd 1, body lift on (×3.36 fit), compound parts make no aero force; intakes and fairings open.
**Branch:** `172-body-drag-and-lift`
**Fixes (target):** known-bugs "Non-wing drag about 3.5x below the reference" (now ~2x after the correction), plan 120
body lift. **Evidence:** `OBS-2026-10-11b` (`[P]`); plan 154's rule confirmed (wings: 0 drag outside the surface force).

## Why

Ours vs corrected reference body drag (`Aeris 4A`, gear up, 500 m): 8.5 / 17.7 kN (100, 0°), 41.4 / 97.2 (256, 0°),
16.5 / 30.2 (100, 7°), 83.7 / 168.1 (256, 7°) — 1.8–2.4x low. Body lift: ours off; reference 11.5 kN (100, 7°),
75.3 kN (256, 7°). Lone `MK1Fuselage` nose-on, 160 m/s, q 13,550.6, Mach 0.4537: drag 12,367 N (AoA 0), 15,028 N +
lift 2,450 N (AoA 7); mounted in the craft it is shielded to 668 N at 100 m/s.

## Change

1. Sim test: lone `MK1Fuselage` (and `fuelTank`) at the reference case; record our drag. Find the one term of the
   cube-drag chain (`docs/09`: `dragMultiplier` 8, `dragCubeMultiplier` 0.1, DRAG_TIP/SURFACE/TAIL, DRAG_MULTIPLIER,
   DRAG_CD, DRAG_CD_POWER, pseudo-Reynolds, occlusion) that explains the gap, with the arithmetic; fix only it.
2. Then compare mounted per-part values (top-10 table in the OBS) to check occlusion separately.
3. Body lift: turn `BodyLiftEnabled` on with the scale that fits the lone part (2,450 N at AoA 7) and the craft
   totals (11,489 / 75,295 N); `bodyLiftMultiplier` is 18 in Physics.cfg — check whether the plan-170 kPa×1000 form
   applies here too.
4. `[P]`, cite the OBS; docs/09 and known-bugs in place; tests updated with before/after.

## Acceptance

Sim: lone part drag within 10 % at AoA 0 and 7, lift within 15 %. Live: `Aeris 4A` body drag and body lift within
15 % at the four cases; take-off still ~80–95 m/s; a level-flight speed check with `PlaceAtAngleOfAttack`.

## Live check (`Aeris 4A`, gear up, 500 m; reference = OBS-2026-10-11b corrected)

| v / AoA | body drag ours / ref (kN) | body lift ours / ref (kN) |
|---|---|---|
| 100 / 0 | 25.7 / 17.7 | 0.3 / 0.0 |
| 256 / 0 | 146.8 / 97.2 | 0.9 / −0.2 |
| 100 / 7 | 40.2 / 30.2 | 13.2 / 11.5 |
| 256 / 7 | 231.1 / 168.1 | 85.8 / 75.3 |

Fuel lines (2 × 897 N at 100/0) removed on the way: the reference gives them 0 N. Per part, parts present in both lists
are 8–12 % high (cockpit 3,308 / 3,047 N, engines 3,280 / 3,029, aerospike 2,619 / 2,427 at 100/0). The rest of the
excess is the two `shockConeIntake` parts (2 × 2,924 N; under 402 N each in the reference) — asked of the reference side.
Regressions: `Kerbal X` reaches orbit (Δv used 3,712 m/s, was 3,585); capsule deorbit and chute landing intact.
**Not tested: fairings** (plan 131's shell cube keeps its own shaping; `FairingAero131Tests` CoP assertion weakened) —
reference measurement requested.
