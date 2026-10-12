# OBS-2026-10-12 — Single-chute capsule: opening and landing speed (logged, reconstruction)

**Status:** complete — **⚠ reconstruction-sourced, read §0**
**Date of run:** 2026-10-12
**Observer:** the project owner flew it with a flight recorder running; Claude wrote the recorder and read the log
**Reference install:** **not the reference install** — the owner's decompiled reconstruction (Activity B), flight scene,
with the reference install's `PartDatabase.cfg` restored (`OBS-2026-10-12-reference-readings-reconstruction.md` §0).
**OS:** Windows 11

**Question id:** Periapsis request 2026-10-12, item 3a (`docs/09` Q5a)
**Cites / promotes into:** Periapsis known-bugs "Chute landing speed too high"

---

## 0. Provenance

Same waiver and arrangement as `OBS-2026-10-11` / `OBS-2026-10-12-reference-readings-reconstruction` §0. The recorder
logs the active vessel's own flight readouts at 10 Hz (`Logs/FlightRecorder-20261012-190952.csv`, 3,024 rows) plus an
event log (chute state changes, part destruction). Sample spacing 0.10–0.12 s of mission time throughout the descent:
**no physics warp during the opening or the landing.** **Confidence ceiling: `[P]`.**

## 1. Craft and profile

From the top: `parachuteSingle` (Mk16 Parachute), `mk1pod.v2` (Mk1 Command Pod), `Decoupler.1` (TD-12 Decoupler),
`solidBooster.v2` (RT-10 "Hammer"). Straight up from the pad; booster burnout, decouple, chute armed at 29.9 km on the
way up (t 35.7 s); apoapsis ≈ 144 km; fall back; landing on terrain at 289.1 m altitude (t 559 s).

## 2. Results

**Chute events** (event log):

| t s | Event | Altitude m | Speed m/s | g at that sample |
|---|---|---|---|---|
| 35.68 | armed | 29,920 (rising) | 1,312.6 | 0.06 |
| 420.42 | semi-deploy | 14,007 | 712.5 | 7.54 |
| 473.10 | full deploy | 1,287 | 139.8 | 1.08 |
| 559.04 | ground contact (radar < 5 m) | 293 | 5.58 | — |

**Peak g** (10 Hz samples): **7.63 g** during semi-deploy (t 420.0, 14,297 m, 738 m/s); **6.93 g** during the full
opening (t 476.48, 852 m, 87 m/s). The flight's overall peak, 12.74 g at t 23.7, is the booster.

**Full opening, vertical speed and g** (from full deploy at 473.1 s):

| t s | Altitude m | Vertical speed m/s | g |
|---|---|---|---|
| 473.12 | 1,282 | −139.7 | 1.08 |
| 474.80 | 1,053 | −134.9 | 1.51 |
| 475.92 | 909 | −117.3 | 3.37 |
| 476.48 | 852 | −87.4 | **6.93** |
| 477.02 | 812 | −62.0 | 5.63 |
| 477.58 | 783 | −42.8 | 4.29 |
| 478.70 | 750 | −20.7 | 2.26 |
| 479.80 | 733 | −11.7 | 1.70 |
| 480.92 | 722 | −7.5 | 1.24 |
| 482.02 | 715 | −5.8 | 1.08 |

From full deploy to within 5 % of the final descent speed: **about 9 s** (most of the drop happens in the 3 s from
475 to 478 s, as the canopy finishes opening).

**Steady descent (item 3a):**

| Height above ground m | Altitude m | Vertical speed m/s | Density kg/m³ |
|---|---|---|---|
| 300 | 589 | −5.66 | 1.046 |
| 100 | 388 | −5.64 | 1.072 |
| 50 | 338 | −5.62 | 1.079 |
| 20 | 309 | −5.34 | 1.083 |
| 5 | 294 | −5.59 | 1.085 |
| touchdown | 289 | **−5.58** | 1.085 |

**Landing speed ≈ 5.6 m/s**, steady from about 600 m altitude down to the ground (290 m altitude, density 1.085).
Hottest part during the whole flight reached 37.7 % of its limit.

## 3. Conclusion

- `mk1pod.v2` + one `parachuteSingle` descends at **5.6 m/s** near 300–600 m altitude in the reconstruction
  (Periapsis: 6.52 m/s; recalled shipped value 5.2 m/s, unconfirmed). `[P]`
- The full opening from 140 m/s peaks at about **6.9 g** and settles in about 9 s. This is a different craft from
  item 2 (`OBS-2026-10-12-main-chute-opening`, Mk1-3 pod + Mk16-XL, shipped game: ≈ 11.25 g, ≈ 4 s).

## 4. Item 5 from the same log — in-flight pressure readout against the stored curve

The same flight logged the vessel's static-pressure readout on the climb and on the fall. Values interpolated to the
stored keyframe altitudes of `16` §5.5 (`Q-16-pressure-model`) between the two bracketing samples:

| Altitude m | Stored kPa | Climbing kPa (diff) | Falling kPa (diff) |
|---|---|---|---|
| 1,241.03 | 84.0292 | 84.1244 (+0.11 %) | 83.9923 (−0.04 %) |
| 2,439.59 | 69.6814 | 69.7965 (+0.17 %) | 69.6470 (−0.05 %) |
| 4,714.94 | 47.9086 | 48.0315 (+0.26 %) | 47.8774 (−0.07 %) |
| 8,815.22 | 22.6321 | 22.7309 (+0.44 %) | 22.6087 (−0.10 %) |
| 12,101.40 | 11.8731 | 11.9378 (+0.55 %) | 11.8487 (−0.21 %) |
| 21,143.10 | 2.0501 | 2.0614 (+0.55 %) | 2.0412 (−0.43 %) |

High on the climb, low on the fall, by an amount that grows with vertical speed (≈ 1.3 km/s near 30 km on the
climb): consistent with the readout lagging the altitude by a fraction of a second. Within that, the in-flight
readout follows the stored curve `[P]` — a run-time confirmation in the reconstruction of `OBS-2026-10-10`.
