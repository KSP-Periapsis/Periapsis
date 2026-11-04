# Observations index

Dated behavioural measurements of the **reference install** (or of Periapsis under test).  
**Method:** [`../11-behavioural-observation.md`](../11-behavioural-observation.md).  
**Template:** [`_TEMPLATE.md`](_TEMPLATE.md).  
**Queue (unrun):** [`QUEUE.md`](QUEUE.md).

Do not put decompiled analysis here. Do not commit game binaries or redistributed art.

## Completed records

| Id | Date | Title | Promoted into |
|---|---|---|---|
| [OBS-2026-10-03](OBS-2026-10-03-launch-site-terrain-heights.md) | 2026-10-03 | Terrain altitude around the launch-site decals — **⚠ reconstruction-sourced, [P] ceiling (§0)** | `14` §7.14.6.2 |
| [OBS-2026-10-07](OBS-2026-10-07-ec-charge-order.md) | 2026-10-07 | Charging fills the soonest-dropped stage's batteries first | plan 076 Block B (design: reversed for charging) |
| [OBS-2026-10-08](OBS-2026-10-08-radial-decoupler-hierarchy.md) | 2026-10-08 | Large radial decoupler: `anchor` and `base` are siblings (Reading B) — **⚠ reconstruction-sourced, [P] ceiling (§0)** | plan 079; `02` §8.9 |
| [OBS-2026-10-10](OBS-2026-10-10-pressure-curve-reconstruction.md) | 2026-10-10 | The game's pressure function reproduces the stored pressure curve (5 of 5 bodies) — **⚠ reconstruction-sourced, [P] ceiling (§0)** | `16` §5.5; plan 146 |
| [OBS-2026-10-11](OBS-2026-10-11-wing-lift-reconstruction.md) | 2026-10-11 | `Aeris 4A` wing lift/drag vs airspeed and AoA (12 cases), lone wing part, lift-off 92.7 m/s; per-part body force; `GDLV3` fairing closed/deployed; intake drag, rocket body lift, drag-cube faces — **⚠ reconstruction-sourced, [P] ceiling (§0)** | `09` lift scale; plan 168 |
| [OBS-2026-10-11b](OBS-2026-10-11b-body-drag-reconstruction.md) | 2026-10-11 | `Aeris 4A` body drag/lift per part, corrected drag table, lone fuselage drag — reconstruction-sourced, `[P]` |
| [OBS-2026-10-12](OBS-2026-10-12-reference-readings-reconstruction.md) | 2026-10-12 | `Aeris 4A` drag/lift/thrust Mach 0.9–2.5; lift vs AoA to 90° (peak 30°); deployed chute ±Y faces; terrain summits (6,767.8 m); RCS axes — **⚠ reconstruction-sourced, shipped drag cubes restored, [P] ceiling (§0)** | `09`; Periapsis request 2026-10-12 |
| [OBS-2026-10-12 chute](OBS-2026-10-12-main-chute-opening.md) | 2026-10-12 | Main chute opening, Mk1-3 pod + Mk16-XL, shipped game: full deploy 863 m / 130 m/s, peak ≈ 11.25 g, ≈ 4 s to settle, lands 4.8 m/s (visual) | Periapsis known-bugs chute jolt |
| [OBS-2026-10-12 single chute](OBS-2026-10-12-single-chute-descent-reconstruction.md) | 2026-10-12 | Mk1 pod + Mk16, logged: lands at 5.6 m/s; full opening from 140 m/s peaks 6.9 g, ~9 s to settle — **⚠ reconstruction-sourced, [P] ceiling (§0)** | `09` Q5a; known-bugs chute landing speed |
| [OBS-2026-10-12 re-entry](OBS-2026-10-12-unshielded-reentry-reconstruction.md) | 2026-10-12 | Pod + FL-T400 + LV-T30 engine-first, 3.2 km/s orbital at 70 km, −10.65°: holds within 0.6° of retrograde, peaks at 40 % of temperature limit, skips out (lowest 49.2 km, q ≤ 1.2 kPa) — **⚠ reconstruction-sourced, [P] ceiling (§0)** | known-bugs re-entry |
| [OBS-2026-11-03 audio clip bindings](OBS-2026-11-03-embedded-audio-clip-bindings.md) | 2026-11-03 | Data census, not a run: what references each of the 187 embedded clips. 170/170 config-unnamed names classified; docking → `couple1..8` [P]; **no jetpack or footstep clip exists** [P]; no data binds the 104 unnamed `EFFECTS` groups. Listening queued (Q-29-clips, Q-29-unnamed-groups) | Periapsis request 2026-11-03 |
| [OBS-2026-10-23 capsule re-entry](OBS-2026-10-23-capsule-reentry-reconstruction.md) | 2026-10-23 | Lone Mk1 pod + chute, 80 × 30 km from apoapsis, SAS retrograde, 10 Hz thermal log: pod skin peaks 1,411 K (64 %) at 33 km, internal 501 K (42 %) at 19 km, shock temp ≈ 6,500 K, peak q 12.3 kPa, survives — **⚠ reconstruction-sourced, [P] ceiling (§0)** | owner request 2026-10-23 |
| [OBS-2026-10-12 round 3](OBS-2026-10-12-round3-reconstruction.md) | 2026-10-12 | `Aeris 4A` per-part drag at Mach 1.1–2.5 (RCS blocks 65–72 % of body drag); terrain grid 5° + two meridians at 0.5° (polar 30.0 m anomaly) — **⚠ reconstruction-sourced, [P] ceiling (§0)** | Periapsis round 3 |

When a record is complete, add a row here and link the file. Update the cited spec with the observation
path and confidence label.
