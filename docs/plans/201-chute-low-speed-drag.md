# 201-chute-low-speed-drag.md — Is there a low-speed drag term every chute is missing?

**Status:** DONE (2026-10-12), no code change: the shared-term hypothesis is refuted by measurement.
**Branch:** `201-chute-low-speed-drag`
**Updates:** known-bugs "Chute landing speed too high", now "`parachuteSingle` landing speed too high".

## Question

Plan 200 left a ~1.6× drag shortfall on the single chute and read the shipped main-chute landing (4.8 m/s) as "ours ~6",
suggesting a term every chute shares at low speed (`DRAG_PSEUDOREYNOLDS` at ρ·v ≈ 7, `DRAG_MULTIPLIER` at Mach ≈ 0).

## Measurements

- Curves from the install's `Physics.cfg` at descent conditions: `DRAG_PSEUDOREYNOLDS` 1.0000 for ρ·v from 1 to 100
  (keys 1 → 1, 100 → 1); `DRAG_MULTIPLIER` 0.5 from Mach 0 to 0.85; `DRAG_TIP` 1, `DRAG_TAIL` 1, `DRAG_CD_POWER` 1.0002 at
  Mach 0.02. No low-speed term exists for a correction to land in.
- Live (Unity MCP + `PeriapsisHarness`): `Launch("Kerbal X")`, `ExecutePartAction(0, "HeatShield2_4294294368",
  "DecoupleHere")`, arm `parachuteLarge_4294312400` (`ActivatePart`), `ChuteDescentReport(14000, 900, 20)`: steady
  5.07 → 4.86 m/s, **4.86 m/s at 10 m**. Shipped game: 4.8 m/s. The large chute agrees within ~1 %.
- Hand check: `parachuteLarge` `DEPLOYED`, flow along Y: (115 × (22.31 + 22.05) + grazing 55) × 0.5 × 8 × 0.1 = 2,062 m²
  drag/q; 2.95 t at ρ 1.2 falls at 4.84 m/s.

## Outcome

The single chute's gap is specific to that part (its `DEPLOYED` cube is the only canopy with side faces larger than its
axial faces), and its references are a reconstruction reading and a recollection. No rule is adopted until a shipped
reading of `mk1pod.v2` + `parachuteSingle` exists; known-bugs records what is needed.
