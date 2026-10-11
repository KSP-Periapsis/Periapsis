# 173-fairing-aero-reference.md — fairing drag and lift against the reference

**Status:** PLANNED (2026-10-11). Evidence recorded; comparison and fix not started.
**Branch:** `173-fairing-aero-reference`
**Fixes (target):** fairing half of known-bugs "Intake and fairing drag unverified against the reference".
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
