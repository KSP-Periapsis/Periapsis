# OBS-2026-10-11b — Body (non-lifting-surface) drag and lift of the `Aeris 4A`; lone fuselage drag

**Status:** complete — **⚠ reconstruction-sourced, same provenance as `OBS-2026-10-11` §0; `[P]` ceiling**
**Date of run:** 2026-10-11. **Observer:** the project owner ran the check; values pasted by the reconstruction side.
Follow-up to `OBS-2026-10-11`. **Only measured values; no code or internal names.**

## Correction to OBS-2026-10-11

Its drag and body-drag columns were too high by 11.8 / 26.1 / 64.0 kN at 100 / 160 / 256 m/s (14 parts were given drag
they do not have). Lift unaffected. Corrected (`Aeris 4A`, 500 m, gear retracted, density 1.0586 kg/m³, N):

| v | AoA | drag | body drag |
|---|---|---|---|
| 100 | 0 | 19,217 | 17,741 |
| 100 | 3 | 32,290 | 23,113 |
| 100 | 7 | 63,550 | 30,211 |
| 100 | 10 | 97,031 | 35,455 |
| 160 | 0 | 42,821 | 39,217 |
| 160 | 3 | 69,069 | 51,178 |
| 160 | 7 | 129,593 | 66,986 |
| 160 | 10 | 193,411 | 78,664 |
| 256 | 0 | 108,154 | 97,262 |
| 256 | 3 | 159,681 | 127,793 |
| 256 | 7 | 265,090 | 168,151 |
| 256 | 10 | 370,001 | 197,969 |

## Body totals

| case | body drag | body lift | drag on the 12 lifting parts |
|---|---|---|---|
| 100 m/s AoA 0 | 17,738 | −33 | 0 |
| 256 m/s AoA 0 | 97,242 | −216 | 0 |
| 100 m/s AoA 7 | 30,206 | 11,489 | 0 |
| 256 m/s AoA 7 | 168,116 | 75,295 | 0 |

The 12 wing / control-surface parts (and 2 fuel lines) contribute **no** drag or lift outside their lifting-surface
force (0 N in all four cases).

## Top 10 parts by body drag (drag / lift, N)

- 100/0: Mark1Cockpit 3,047/0; turboFanEngine 3,029/0; turboFanEngine 3,028/0; toroidalAerospike 2,427/0; fuelTank.long 812/0; MK1Fuselage 668/0; fuelTank 415/0; fuelTank 415/0; RCSBlock.v2 402/−15; RCSBlock.v2 402/−15
- 256/0: Mark1Cockpit 18,002/0; turboFanEngine 16,379/0; turboFanEngine 16,371/0; toroidalAerospike 13,118/0; fuelTank.long 4,392/0; MK1Fuselage 3,611/0; RCSBlock.v2 2,288/−98 ×2; fuelTank 2,246/0; fuelTank 2,243/0
- 100/7: Mark1Cockpit 4,439/1,124; turboFanEngine 4,311/1,211; 4,310/1,208; fuelTank.long 3,232/2,261; toroidalAerospike 2,742/313; MK1Fuselage 1,897/1,159; fuelTank 1,647/1,149 ×2; dockingPortLateral 1,031/685; advSasModule 602/244
- 256/7: Mark1Cockpit 25,943/7,365; turboFanEngine 23,705/7,939; 23,698/7,918; fuelTank.long 18,203/14,815; toroidalAerospike 14,918/2,049; MK1Fuselage 10,628/7,597; fuelTank 9,276/7,531 ×2; dockingPortLateral 5,797/4,492; advSasModule 3,417/1,596

## Lone part, nothing attached, nose-on, 160 m/s, q 13,550.6 Pa, Mach 0.4537

- MK1Fuselage: AoA 0 drag 12,367; AoA 7 drag 15,028, lift 2,450
- fuelTank: AoA 0 drag 12,366; AoA 7 drag 15,026, lift 2,449
- The same MK1Fuselage mounted in the craft: 668 N at 100 m/s AoA 0 (alone at that q ≈ 4,830 N).
