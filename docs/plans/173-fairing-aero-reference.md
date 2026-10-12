# 173-fairing-aero-reference.md — fairing drag and lift against the reference

**Status:** DONE (2026-10-11). The closed shell cube no longer gets a taper credit; fairing drag within 1–6 % of the
reference closed. Intake drag and the body-lift distribution (see known-bugs) are deferred.
**Branch:** `173-fairing-aero-reference`
**Fixes:** fairing half of known-bugs "Intake and fairing drag unverified against the reference".
**Evidence:** `docs/observations/OBS-2026-10-11-wing-lift-reconstruction.md` §4.6 (`GDLV3`, `[P]`).

## What the reference says (summary of §4.6)

- Parts inside a closed fairing make **0 N** in every case (11 parts) — compare with plan 131's shielding.
- The closed `fairingSize2` part itself carries the shell: 11,764 N at 100 m/s / 0° (68,487 N at 256), with body lift at
  AoA (6,476 N at 100/7, 42,439 N at 256/7). Alone (bottom face exposed) it is 21,793 N at 100/0.
- Closed total drag is **lower** than deployed (61.4 vs 66.4 kN at 100/0): the exposed payload adds 7.4 kN while the
  fairing part drops from 11,764 to 9,401 N. Lift at 7° is higher closed (32.9 vs 28.8 kN at 100 m/s).

## Plan

1. Harness: `GDLV3` on the pad, `PlaceAtAngleOfAttack` (vertical vehicle axis) at the six cases, closed and with the
   shell jettisoned; `DragBreakdown` per part. Table ours vs reference.
2. Find which term differs (plan 131 shell cube, its exemption from plan 172's Cd-1 rule, shielding, body lift on the
   shell) and fix only that, `[P]`. Restore the `FairingAero131Tests` CoP assertion if the reference supports it.
3. Same for the intakes once their reference arrives (`shockConeIntake`, 2 × 2,924 N vs < 402 N).

## Outcome

**Cause.** Plan 131's shell cube gave the top face a taper coefficient (0.1 for a pointed shell) and exempted the cube
from plan 172's rule that a coefficient of 1 or less flies at Cd 1. Every stored cube follows that rule and matches the
reference, pointed nose cones included (`pointyNoseConeB` 6,666 N against 6,366 N at 160/0), so the shell got a drag
credit nothing else gets. **Fix:** the exemption is removed (`DragCubeSampler.FaceCd`); the cube is otherwise unchanged.

**Live check** (`PeriapsisHarness.AeroCaseSweep`, new, `GDLV3` on the pad, 500 m air), fairing part drag / lift, N:

| Case | Before | After | Reference |
|---|---|---|---|
| 100/0 | 2,355 | 12,177 / 112 | 11,764 / 0 |
| 160/0 | 4,887 | 26,551 / 179 | 26,327 / 0 |
| 256/0 | 11,266 | 72,034 / 285 | 68,487 / 0 |
| 100/7 | 5,225 | 19,711 / 6,900 | 19,302 / 6,476 |
| 160/7 | 10,918 | 42,957 / 17,554 | 43,131 / 16,578 |
| 256/7 | 25,503 | 115,767 / 44,721 | 111,501 / 42,439 |

Closed totals after: 64.0 / 138.3 / 363.0 kN at AoA 0 against 61.4 / 136.4 / 344.7. Deployed (fairing action fired):
fairing part 10,157 / 22,312 / 61,636 N against 9,401 / 21,114 / 55,712; exposed payload parts within about 10 %
(`fuelTank.long` 2,956 against 2,701 N at 100/0), `Decoupler.1` 56 against 14 N. Shielding (11 parts at 0 N) matched
before and after. `FairingAero131Tests` now asserts the closed shell drags more than the base plate, as the reference does.

**Not done.** Lone-fairing case not run (needs a hand-built craft). Lift at AoA is high on the rest of the rocket
(known-bugs, "Body lift distributed differently"). The plan 172 CoP assertion was not restored: the reference gives
forces, not centres.

**Correction (2026-10-12, plan 174).** The reference cubes behind this comparison were flattened to coefficient 1.0 by the
reconstruction (`OBS-2026-10-11` section 4.8), so they are not the shipped game. Plan 174 restores coefficient shaping for
every cube, including the shell; the fix above is withdrawn and the GDLV3 table here is not a reference.
