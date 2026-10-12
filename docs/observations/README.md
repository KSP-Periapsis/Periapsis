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

When a record is complete, add a row here and link the file. Update the cited spec with the observation
path and confidence label.
