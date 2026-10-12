# OBS-2026-10-12 — Reference readings: transonic drag and thrust, stall, chute faces, terrain peaks, RCS axes

**Status:** complete for items 1, 3b, 4, 6, 8 of the Periapsis request of 2026-10-12 — **⚠ reconstruction-sourced, read §0**
**Date of run:** 2026-10-12
**Observer:** the project owner ran the check; Claude wrote it and recorded the result
**Reference install:** **not the reference install.** Readings come from the owner's *decompiled reconstruction*
(Activity B, `unity-merged/ExportedProject`), Unity editor, Play Mode, flight scene. Version string not recorded.
**OS:** Windows 11

**Question id:** Periapsis request 2026-10-12, items 1, 3b, 4, 6, 8 (items 2, 3a, 5, 7 need flights; not covered here)
**Cites / promotes into:** `09` lift curve / Q5a; Periapsis known-bugs (transonic, chute, stall, terrain, RCS)

---

## 0. Provenance

1. Same arrangement as `OBS-2026-10-11` §0 (owner's waiver recorded in the workshop `CLAUDE.md`, 2026-10-11, extended
   2026-10-12): Claude read the reconstruction's source to write an editor menu script there; only measured values
   enter this repo.
2. **Before this run the reconstruction's `PartDatabase.cfg` was replaced by the reference install's file**
   (byte-identical; the reconstruction's own file, with flat drag-cube coefficients on 411 of 471 parts, is kept as
   `PartDatabase.reconstruction-flat-2026-10-11.cfg.bak`; `OBS-2026-10-11` §4.8). Drag-cube values below are therefore
   the shipped game's cubes under the reconstruction's force law. Three parts present only in the reconstruction are
   still generated flat (`rocketNoseCone_v3`, `liquidEngine2_v2`, `EnginePlate5`; none used here).
3. Forces are evaluated for the stationary craft (one evaluation per case, no motion), at 500 m air unless stated.

**Confidence ceiling: `[P]`.**

## 1. Item 1 — `Aeris 4A` drag, lift and thrust above Mach 0.73

500 m, AoA 0 (flow along the cockpit axis), gear up, density 1.0585 kg/m³, mass 19,360 kg. Thrust is the
full-throttle value the engine's own curves give at that air and Mach, **with no limit from intake air supply** (not
applied). The craft carries two `turboFanEngine` and one `toroidalAerospike` (a rocket; listed separately).

| Mach | Speed m/s | q Pa | Drag N | Lift N | Wing-surface drag N | Wing-surface lift N | Thrust per `turboFanEngine` N | `toroidalAerospike` N |
|---|---|---|---|---|---|---|---|---|
| 0.9 | 317.4 | 53,320 | 64,438 | 75,127 | 21,693 | 75,319 | 243,094 | 154,429 |
| 1.1 | 387.9 | 79,651 | 126,859 | 101,234 | 84,558 | 101,491 | 277,298 | 154,429 |
| 1.5 | 529.0 | 148,112 | 144,347 | 172,670 | 79,017 | 173,109 | 313,457 | 154,429 |
| 2.0 | 705.3 | 263,310 | 193,701 | 274,707 | 114,440 | 275,405 | 347,416 | 154,429 |
| 2.5 | 881.7 | 411,422 | 274,277 | 383,835 | 156,774 | 384,811 | 364,548 | 154,429 |

`turboFanEngine` curve values (both engines identical): atmCurve **0.8673** at its input 0.8641 (= density × 0.8163)
in every row; velCurve **2.1562 / 2.6348 / 3.4998 / 4.6422 / 5.4080** at Mach 0.9 / 1.1 / 1.5 / 2.0 / 2.5; their
product 1.870 / 2.285 / 3.035 / 4.026 / 4.690 comes out of the engine's flow cap (`flowMultCap` 2.0) as **1.870 /
2.133 / 2.411 / 2.672 / 2.804**; Isp 4,000 s; thrust limiter 100 %.

**Level-flight top speed: not established.** Solving lift + thrust·sin α = weight at each speed and comparing
thrust·cos α with drag gives 1,518 m/s at 500 m and 1,550 m/s at 5 km, but that includes the rocket at full thrust and
ignores intake air supply, so it is not the jet craft's top speed. Jets alone at 500 m (subtracting the rocket's
154,429 N): excess thrust +139 kN at 1,300 m/s, +23 kN at 1,400 m/s, −123 kN at 1,500 m/s (crossing near 1,416 m/s),
still without the air-supply limit. A flight is needed for a top speed.

Drag with the shipped cubes is much lower than the flat-cube drag of `OBS-2026-10-11`: at 160 m/s, AoA 0, **17,912 N**
total (14,308 N outside the wing surfaces) against 42,821 N (39,217 N) there (§2 below; `OBS-2026-10-11` §4.2).

## 2. Item 4 — lift against angle of attack (stall)

160 m/s, 500 m, q 13,548.8 Pa, Mach 0.4537. Lone `deltaWing` = lifting-surface force only; `Aeris 4A` = whole vessel
(AoA from the cockpit axis). N.

| AoA ° | `deltaWing` lift | `deltaWing` drag | `Aeris 4A` lift | `Aeris 4A` drag | `Aeris 4A` wing-surface lift |
|---|---|---|---|---|---|
| 0 | 0 | 566 | 53,018 | 17,912 | 53,077 |
| 5 | 62,739 | 6,349 | 317,354 | 61,469 | 305,489 |
| 10 | 123,789 | 23,411 | 595,766 | 149,970 | 549,544 |
| 15 | 181,350 | 51,095 | 873,591 | 279,966 | 776,489 |
| 20 | 232,399 | 87,982 | 1,132,737 | 445,934 | 976,414 |
| 25 | 270,992 | 132,227 | 1,336,741 | 638,583 | 1,116,258 |
| 27.5 | 282,235 | 155,827 | 1,403,889 | 738,717 | **1,151,315** |
| **30** | **286,947** | 179,251 | **1,416,046** | 823,036 | 1,133,082 |
| 32.5 | 269,299 | 194,878 | 1,366,740 | 895,926 | 1,056,379 |
| 35 | 248,557 | 212,820 | 1,302,691 | 972,407 | 968,948 |
| 40 | 201,860 | 242,869 | 1,144,016 | 1,088,677 | 777,562 |
| 50 | 111,973 | 240,203 | 791,771 | 1,067,569 | 423,511 |
| 60 | 49,893 | 208,161 | 469,153 | 945,575 | 184,400 |
| 70 | 15,318 | 172,444 | 189,446 | 811,172 | 54,462 |
| 80 | 1,953 | 145,659 | 25,673 | 713,318 | 6,471 |
| 90 | 0 | 135,822 | 0 | 682,215 | 0 |

The 2.5° steps between 0 and 40° (in the raw output) rise monotonically to the peaks shown. **Lone-wing lift peaks at
AoA 30°**; whole-craft lift also peaks at 30°, its wing-surface part at 27.5° (the wings sit at a positive incidence to
the cockpit axis, `OBS-2026-10-11` §4.3).

## 3. Item 3b — lone deployed `parachuteSingle`, which end face meets the flow

Cubes as loaded (shipped values): `DEPLOYED` area ±X 72.79, ±Y 52.78, ±Z 73.5 m²; drag +X 7.569, −X 7.568,
**+Y 8.568, −Y 6.533**, +Z 7.509, −Z 7.474. `SEMIDEPLOYED` and `PACKED` also present. Evaluated with `DEPLOYED` weight 1
and the others 0, nothing attached:

| Speed m/s | Altitude m | q Pa | Drag, +Y face leading N | Drag, −Y face leading N | drag / q m² |
|---|---|---|---|---|---|
| 5 | 0 | 15.312 | 5,151.6 | 5,151.6 | 336.436 |
| 10 | 0 | 61.249 | 20,606.2 | 20,606.2 | 336.434 |
| 50 | 0 | 1,531.2 | 515,283 | 515,254 | 336.518 / 336.499 |
| 5 | 500 | 14.414 | 4,849.5 | 4,849.5 | 336.436 |
| 10 | 500 | 57.658 | 19,398.0 | 19,398.0 | 336.434 |
| 50 | 500 | 1,441.4 | 485,074 | 485,045 | 336.520 / 336.500 |

**Which end leads makes no difference** (≤ 0.006 %); drag / q = 336.44 m² at descent speeds.

## 4. Item 6 — terrain altitude on the home body

0.1° grid over the whole body; the best sample in each 2° × 2° cell; the 15 highest cells refined to 0.0001°.

| Point | Latitude | Longitude | Altitude m |
|---|---|---|---|
| **Highest found** | 61.5996 | 46.3308 | **6,767.83** |
| second summit, same massif | 61.6130 | 46.1143 | 6,602.99 |
| | −74.4001 | −17.5425 | 6,583.41 |
| | −6.5940 | 113.6160 | 6,438.37 |
| | −14.4463 | 71.9585 | 6,438.03 |
| near sea level | −74.2500 | −52.5500 | 3.47 |
| launch-site area | −0.0972 | −74.5577 | 64.78 |
| sea floor | 0.0000 | 0.0000 | −846.72 |
| | −30.0000 | 120.0000 | 1,230.33 |

Negative = below sea level (ocean above). A first 0.5° pass had missed the top summit (best 6,437 m).

## 5. Item 8 — RCS thrust directions (part-local axes, part as loaded)

| Part | Nozzles | Axis used | Push direction(s) in part axes |
|---|---|---|---|
| `vernierEngine` | 1, at (−0.101, −0.201, 0) | nozzle +Y | nozzle +Y = part −X; **push +X** |
| `mk1-3pod` | 8, at y = −0.18, ±0.75 / ±0.9 m | nozzle +Y | ±X (4) and ±Z (4); **none has a component along part Y** (the pod axis) |
| `RCSBlock.v2` | 9 | nozzle +Y | every nozzle **pushes along its own −Y**: part ±Z (4), ±Y (4), +X (1) |

So no `mk1-3pod` nozzle can push along the pod axis; a fore/aft translate gets no thrust from it (geometric reading;
not flown).

## 6. Not covered

Items 2, 3a, 5 and 7 need flights (a guide was given to the owner for the shipped game).
