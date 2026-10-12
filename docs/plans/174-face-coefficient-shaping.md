# 174-face-coefficient-shaping.md — does a face's stored coefficient shape its drag?

**Status:** DONE (2026-10-12). Every face is shaped by `DRAG_CD` again (plan 172's Cd-1 rule withdrawn); body-lift scale
refit 3.36 -> 2.47. Per-shape body-lift misfit (nose cone, booster) deferred to known-bugs.
**Branch:** `174-face-coefficient-shaping`
**Fixes:** known-bugs "Intake drag unverified against the reference"; `asasmodule1-2` drag 2x high.
**Evidence:** `docs/observations/OBS-2026-10-11-wing-lift-reconstruction.md` section 4.7 (`[P]`).

## Findings

Our cubes for `shockConeIntake` and `asasmodule1-2` are the reference's as-loaded faces to 4 decimals
(harness `DescribeDragCubes`). The reference reads **coefficient 1.0 on every face** of the other `GDLV3` parts, where
our `PartDatabase` cubes have stored values below 1 (`pointyNoseConeB` tip 0.4498, `solidBooster1-1` ends 0.86 / 0.65).

Harness `SetUnitCd(false)` shapes every face by `DRAG_CD` (the rule before plan 172). Drag, N:

| Part, case | Cd-1 rule (plan 172) | Shaped | Reference |
|---|---|---|---|
| `shockConeIntake` mounted, 100/0 | 2,924 | 324 | 300 |
| same, 160/0 / 256/0 | 6,429 / 17,870 | 655 / 1,378 | 627 / 1,298 |
| same, 160/7 / 256/7 | 7,250 / 20,050 | 930 / 2,019 | 895 / 1,906 |
| `asasmodule1-2`, 160/0 | 504 | 276 | 256 |
| `pointyNoseConeB`, 160/0 | 6,666 | 1,154 | 6,366 |
| `solidBooster1-1`, 160/0 | 12,131 | 5,211 | 11,985 |
| `GDLV3` closed total, 160/0 | 138,349 | 46,817 | 136,353 |

So the reference shapes by the coefficient it loaded: parts it loads with their stored values (intake, SAS) match
shaping, and parts it loads at 1.0 match plan 172's rule, which is the same thing at coefficient 1. Plan 172's
lone-tank evidence fits the same reading if the reference loaded those tanks at 1.0 as well. Neither rule fits every
part with our data, and nothing in the part configs we read tells the two groups apart.

## Question sent to the reference side

Why `pointyNoseConeB`, `solidBooster1-1`, `Rockomax64.BW`, `fairingSize2`, `engineLargeSkipper.v2` (and the lone
`fuelTank` / `MK1Fuselage` of `OBS-2026-10-11b`) load at coefficient 1.0 while `shockConeIntake` and `asasmodule1-2`
keep theirs; a census over all parts if possible.

## Plan once answered (superseded by the outcome below)

If the 1.0 values are a property of the original's loading (a rule we can state from data), apply that rule and shape
every face by `DRAG_CD`; re-run `AeroCaseSweep` on both craft against sections 4.6 and 4.7 and the plan 172 lone-part
cases. If they are an artefact of the reconstruction, shape by the stored coefficient and re-check plan 172's ascent and
take-off numbers, since whole-craft drag would drop a lot.

## Outcome

**Answer** (`OBS-2026-10-11` sections 4.8, 4.9): the reconstruction rewrites its own cube database at load and flies 402 of
471 parts with every coefficient flat at 1.0, a defect; the shipped file keeps the stored values. Lone parts flown with
the shipped cubes match our pre-plan-172 shaped rule. So shaping is the rule, and every reference value for a flat-group
part (plan 172's fit, plan 173's `GDLV3` comparison, most of section 4.6) is not a reference for the shipped game.

**Change.** `DragCubeSampler.FaceCd` shapes every face by `DRAG_CD` (extrapolated above 1). The switch and `SetUnitCd` are
gone. `BodyLiftFitScale` 3.36 -> 2.47 (fit to lone `MK1Fuselage` / `fuelTank` at 160/7). Plan 173's fairing test reverts
to plan 131's assertion; the shell's taper coefficient applies again.

**Sim** (`LoneBody172Tests`, 12 cases, install cubes), lone parts against section 4.9's shipped-cube rows: drag at AoA 0
exact for `MK1Fuselage`, `fuelTank`, `pointyNoseConeB`, `solidBooster1-1` at 100 / 160 / 256 m/s; AoA 7 drag within 0.7 %
for the first three, booster 8 % low; body lift within 1.1 % for the tanks, booster 11 % low, nose cone 18 % low.

**Live** (`AeroCaseSweep`, `Aeris 4A`): `shockConeIntake` mounted 324 / 655 / 1,378 N nose-on against 300 / 627 / 1,298;
930 / 2,020 N at 160/7 and 256/7 against 895 / 1,906; lift 524 against 479 at 160/7. Whole-craft drag at 100/0 falls
29.6 -> 13.2 kN. Not re-checked: take-off speed and ascent, which this changes.
