# OBS-2026-10-12 — Unshielded pod + tank + engine, engine-first entry at 3.2 km/s (logged, reconstruction)

**Status:** complete — **⚠ reconstruction-sourced, read §0**
**Date of run:** 2026-10-12
**Observer:** the project owner flew it with the flight recorder running; Claude wrote the recorder and read the log
**Reference install:** **not the reference install** — the owner's decompiled reconstruction (Activity B), flight scene,
with the reference install's `PartDatabase.cfg` restored (`OBS-2026-10-12-reference-readings-reconstruction.md` §0).
**OS:** Windows 11

**Question id:** Periapsis request 2026-10-12, item 7
**Cites / promotes into:** Periapsis known-bugs "Re-entry: an unshielded stack turns broadside and burns"

---

## 0. Provenance

Same waiver and arrangement as the other 2026-10-12 reconstruction records. Log:
`Logs/FlightRecorder-20261012-192248.csv` (2,057 rows at 0.10 s, no time warp during the atmosphere pass) and its
event log (no chute, no part above 90 % of its temperature limit, no part destroyed). **Confidence ceiling: `[P]`.**

## 1. Craft and start

From the top: `mk1pod.v2` (Mk1 Command Pod), `fuelTank` (FL-T400, full), `liquidEngine.v2` (LV-T30 "Reliant"); nothing
else. Cheat-menu orbit: semi-major axis 11,690,573 m, eccentricity 0.94447, inclination 0 — chosen so the craft
crosses 70 km at **3,200 m/s orbital speed** and −10° (periapsis 49.2 km). Pointed engine-first (pod nose on the
retrograde marker), plain stability assist on, no further input.

At the 70 km crossing the log reads **surface speed 3,007.8 m/s, flight-path angle −10.65°** (surface-relative; the
body's rotation accounts for the difference from 3,200 m/s).

## 2. Results

Times from the 70 km crossing.

| t s | Altitude m | Surface speed m/s | Angle off retrograde ° | g | q kPa | Hottest part (fraction of limit) |
|---|---|---|---|---|---|---|
| 0 | 69,992 | 3,008 | 11.4 | 0.00 | 0.0 | `mk1pod.v2` 0.258 |
| 5 | 67,467 | 3,014 | 0.6 | 0.00 | 0.0 | 0.258 |
| **10** | 64,940 | 3,021 | **0.6** | 0.00 | 0.1 | 0.258 |
| **20** | 60,427 | 3,033 | **0.5** | 0.00 | 0.2 | 0.295 |
| **30** | 56,652 | 3,042 | **0.4** | 0.01 | 0.3 | 0.349 |
| 50 | 51,380 | 3,053 | 0.2 | 0.02 | 0.8 | `liquidEngine.v2` 0.359 |
| 73.8 | **49,156** (lowest) | ~3,052 | 0.0 | 0.03 | 1.2 | 0.397 |
| 100 | 51,813 | 3,040 | 0.2 | 0.02 | 0.8 | 0.369 |
| 148 | 70,000 (exit) | ~3,000 | — | — | — | — |

- The 11.4° at t 0 is the hand-set attitude; stability assist brought it to 0.6° within 5 s and it then **stayed
  within 0.6° of retrograde for the whole pass**.
- **No part overheated**: the hottest reached 39.7 % of its limit (engine, at the lowest point). No part was lost.
- Peak dynamic pressure **1.2 kPa**, peak g 0.03. The craft **left the atmosphere again** after 148 s at about
  3,000 m/s (periapsis 49 km is too high for one pass to capture it).

## 3. Conclusion

- From this start, the stack **does not turn broadside and does not burn** in the reconstruction: it holds
  engine-first within 0.6° and peaks at 40 % of its temperature limit, because the air it meets is thin (q ≤ 1.2 kPa,
  lowest point 49 km). `[P]`
- This differs sharply from Periapsis (broadside by about 30 s, everything overheats). Before reading that as a
  physics difference, check that Periapsis's starting placement gives the same path: here 3,200 m/s is the
  *orbital* speed (3,008 m/s surface-relative at 70 km), the path bottoms out at 49.2 km, and q stays below 1.2 kPa.
  A deeper path would need a lower periapsis.

## 4. Note added 2026-10-12: which SAS mode

The owner was asked which SAS mode was on. The log answers it: the flight-path angle went from −10.65° at entry to
about +10° at exit, a swing of about 20° of the retrograde direction, yet the angle off retrograde stayed within 0.6°
and the hand-set 11.4° was pulled to 0.6° within 5 s. Plain stability assist holds a fixed attitude and would have
drifted by roughly the same 20°; this is **retrograde hold** (SAS steering onto the marker). So "holds engine-first"
above is SAS doing the steering, not the stack being stable by itself — the SAS-off run (round 3 item 2b) answers that.

## 5. Run 2: same start, SAS off (round 3 item 2b, 2026-10-12)

Log `Logs/FlightRecorder-20261012-210447.csv` (2,291 rows, 0.10–0.12 s spacing, no warp). Same craft and orbit;
pointed engine-first with retrograde hold, SAS switched off above 70 km, no input after. 70 km crossing: 3,007.9 m/s
surface, −10.65°. Exit above 70 km after 148 s. Angle off retrograde: **0° = engine-first, 180° = nose-first**; the
angle is unsigned, so a swing through nose-first reads as a rise to ~180° and a fall again.

| t s | Alt km | Angle ° | q kPa | | t s | Alt km | Angle ° | q kPa |
|---|---|---|---|---|---|---|---|---|
| 0 | 70.0 | 0.6 | 0.00 | | 64 | 49.5 | 174.5 | 1.11 |
| 10 | 64.8 | 0.7 | 0.06 | | 74 | 49.2 | 101.6 | 1.18 |
| 20 | 60.3 | 2.9 | 0.16 | | 84 | 49.6 | 86.4 (min) | 1.10 |
| 25 | 58.3 | 8.3 | 0.25 | | 95 | 50.9 | 101.3 | 0.88 |
| 30 | 56.5 | 27.1 | 0.34 | | 108 | 53.7 | 177.0 | 0.55 |
| 35 | 54.9 | 70.4 | 0.45 | | 116 | 56.0 | 101.0 | 0.37 |
| 38 | 54.1 | 110.2 | 0.52 | | 126 | 59.6 | 59.5 (min) | 0.19 |
| 42 | 53.0 | 174.2 | 0.62 | | 135 | 63.4 | 87.0 | 0.08 |
| 48 | 51.7 | 99.6 | 0.78 | | 148 | 70.0 | 147.4 | 0.00 |
| 53 | 50.8 | **61.0** (min) | 0.90 | | | | | |

(1 Hz values for the whole pass are in the log.)

- **Engine-first is not stable without SAS.** The stack starts to turn at q ≈ 0.1 kPa (angle 1° at 13 s), passes
  broadside (90°) at 36 s and reaches nose-first (174°) at 42 s.
- **It then oscillates about nose-first without settling**: swinging through 180° to minima of 61° (53 s), 86° (84 s,
  near peak q) and 59.5° (126 s), i.e. an amplitude of about 95–120° either side of nose-first, with nose-first
  passages at 42, 64 and 108 s. Little damping over the pass; the owner saw the same ("turned nose first, kept
  wobbling back and forth").
- **Heating**: hottest part `mk1pod.v2` at 70.8 % of its limit (t ≈ 67 s, 49.3 km) — higher than with SAS (39.7 %),
  as the pod faces the flow for part of the time; nothing reached 90 %, nothing was lost.
- So with SAS off this stack **turns broadside within about 35 s and then pendulums about nose-first** at these low
  dynamic pressures. `[P]`
