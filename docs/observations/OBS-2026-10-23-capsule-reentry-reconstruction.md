# OBS-2026-10-23 — Lone capsule, 80 km × 30 km entry from apoapsis, retrograde hold (logged, reconstruction)

**Status:** complete — **⚠ reconstruction-sourced, read §0 before citing**
**Date of run:** 2026-10-23
**Observer:** the project owner ran it; Claude wrote the recorder and read the log
**Reference install:** **not the reference install** — the owner's decompiled reconstruction (Activity B,
`unity-merged/ExportedProject`), Unity editor, Play Mode, flight scene. Version string not recorded.
**OS:** Windows 11

**Question id:** none in `QUEUE.md`; owner request 2026-10-23 (re-entry heating, capsule only)
**Cites / promotes into:** nothing yet. Compare `OBS-2026-10-12-unshielded-reentry-reconstruction.md`.
**Data:** `data/OBS-2026-10-23-capsule-reentry.csv` (7,187 rows; vessel columns + 10 thermal columns per part)

---

## 0. Provenance

1. **The source is the decompiled reconstruction, not the shipped game.** Decompiler-artefact bugs there could
   affect what was measured.
2. **Decompiled source was read to write the recorder.** At the owner's explicit waiver (2026-10-23, recorded in the
   workshop `CLAUDE.md`), Claude read the reconstruction's orbit-setting, autopilot-mode and part/vessel thermal field
   declarations and wrote `Assets/Editor/ReentryHeatingTest.cs` there. **Only measured values enter this repo**; this
   record contains no code and no description of how heating is computed.
3. The column names in the CSV are the recorder's own labels. The part names (`mk1pod.v2`, `parachuteSingle`) are
   part identifiers quoted as byte-match strings.

**Confidence ceiling: `[P]`.** Anything promoted from this record is `[P]` at most, until a shipped-game reading
agrees.

## 1. Setup

- Vessel: `mk1pod.v2` with `parachuteSingle` on top, 0.94 t. The chute was included on purpose so the pod could
  land intact (owner, 2026-10-23); it is not a heat shield and sits on the leeward end when retrograde. Starting temperatures about 310 K.
- Part constants as loaded: pod max internal temperature 1200 K, max skin temperature 2200 K, thermal mass 754.9,
  skin thermal mass 5.11, emissivity 0.4, radiative area 6.39 m². Chute 2500 K / 2500 K, 79.3 / 0.73, 0.7, 0.91 m².
- The orbit was set directly: home planet (R = 600 km), equatorial, apoapsis 80 km, periapsis 30 km
  (semi-major axis 655 km, e = 0.0382), starting at apoapsis. Starting speed: orbital 2235.0 m/s, surface 2036.8 m/s.
- SAS on, retrograde hold accepted. Settled within 5° of retrograde by t = 8.1 s.
- Sampling: 10 Hz (median 0.10 s). **One 62.6 s gap** between about t = 204 s and t = 267 s: the owner confirmed
  this was time warp down to the atmosphere. Everything before it is vacuum (Mach 0, q 0, external temperature 4 K
  in every sample), so no heating was skipped. The largest attitude error after settling (11.5°) is the first sample
  after the warp.
- Chute deployed by the owner near the ground. The run ended landed at 1,174 m altitude, 5.4 m/s.

## 2. Results

Selected samples (pod = `mk1pod.v2`; full series in the CSV):

| t s | alt m | speed m/s | Mach | q kPa | ext. temp K | pod skin K | pod internal K | pod conv. flux kW | pod rad. flux kW | chute skin K |
|---|---|---|---|---|---|---|---|---|---|---|
| 0 | 79,998 | 2,037 | 0 | 0 | 4 | 310.3 | 310.8 | 0 | −1.3 | 310.1 |
| 266.8 | 70,004 | 2,074 | 0 | 0 | 4 | 300.2 | 310.0 | 0 | −1.0 | 300.2 |
| 296.8 | 67,837 | 2,082 | 7.17 | 0.006 | 6,472 | 411.5 | 311.1 | 102.5 | −3.5 | 357.6 |
| 386.8 | 60,504 | 2,098 | 7.12 | 0.076 | 6,509 | 716.1 | 332.4 | 349.8 | −29.6 | 522.3 |
| 476.8 | 51,794 | 2,085 | 6.75 | 0.360 | 6,479 | 1,025.1 | 376.0 | 661.5 | −124.9 | 690.8 |
| 536.8 | 44,474 | 2,021 | 6.22 | 1.063 | 6,329 | 1,244.2 | 417.6 | 941.4 | −261.8 | 808.8 |
| 596.9 | 34,100 | 1,770 | 5.47 | 4.243 | 5,734 | 1,409.1 | 467.9 | 1,125.4 | −359.1 | 903.1 |
| 626.9 | 26,913 | 1,363 | 4.46 | 9.732 | 3,219 | 1,193.0 | 492.7 | 647.1 | −201.5 | 832.8 |
| 656.9 | 18,884 | 676 | 2.28 | 11.454 | 680 | 476.8 | 500.8 | −52.2 | −6.0 | 491.8 |
| 716.9 | 5,652 | 196 | 0.61 | 10.700 | 254 | 340.8 | 493.7 | −203.8 | −1.0 | 377.9 |
| 816.4 | 1,174 | 5.4 | 0.02 | 0.014 | 299 | 414.7 | 484.0 | −21.4 | −2.9 | 340.1 |

Events and peaks:

- **Heating onset** (external temperature above air temperature): t = 266.9 s, 69,997 m, 2,074 m/s. The first
  sample after the time warp, which the owner ended at the atmosphere boundary. The last pre-warp sample was in vacuum.
- **Peak external (shock) temperature** 6,512 K at t = 410.6 s, 58,362 m, 2,099 m/s.
- **Peak pod convective flux** 1,131.8 kW at t = 591.7 s, 35,191 m, 1,811 m/s. The peak of the convective flux summed
  over all parts is about the same (1,131.8 kW at t = 591.6 s).
- **Peak pod skin** 1,411.3 K at t = 601.3 s, 33,141 m, 1,730 m/s, which is **64 % of skin max** (2200 K).
- **Peak pod internal** 500.8 K at t = 655.3 s, 19,300 m, which is **42 % of max** (1200 K).
- **Peak chute skin** 907.0 K, which is 36 % of its max. Peak chute internal 501.3 K.
- **Peak dynamic pressure** 12.26 kPa at t = 646.8 s.
- **Peak g** 6.91 at t = 741.2 s, 1,710 m, 92.8 m/s. This is chute deployment, not entry. The entry deceleration
  peak is earlier and lower; it is in the CSV.
- No part reached 90 % of any temperature limit, and no part was destroyed.
- Pod exposed and unexposed skin diverge during heating (e.g. 411.5 K vs 338.4 K at t = 296.8 s) and coincide
  again after it (414.7 K vs 414.7 K at the end).

## 3. Conclusion

A lone capsule held retrograde survives this entry with margin: 64 % of its skin limit and 42 % of its internal
limit. The skin peaks about 10 s after peak convective flux and about 45 s before peak dynamic pressure. The interior
lags further and peaks at about 19 km, after the skin has already cooled below it. Note that the external temperature
is almost flat at about 6,500 K from 68 to 50 km, while q rises by two orders of magnitude, so in this run the flux
follows density more than shock temperature.

## 4. Not covered

- Free-attitude (SAS off) run. The recorder supports it (`Start (free attitude)`); it has not been run.
- Any shipped-game comparison. That comparison is required before anything above leaves `[P]`.
