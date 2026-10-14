# OBS-2026-10-14 — Home-planet terrain on a grid, and lone-part body lift vs AoA (reconstruction)

**Status:** complete
**Date of run:** 2026-10-14
**Observer:** owner (ran the menus), Claude (wrote the menus, wrote this record)
**Reference install:** none — readings come from the reconstruction (see §0)
**Cites / promotes into:** terrain elevation-map scale; body-lift shape dependence. Everything here is capped at `[P]`.

---

## 0. Provenance (read first)

These values were measured in the decompiled reconstruction under the owner's waiver of 2026-10-14 (recorded in
the workshop `CLAUDE.md`). Claude read reconstruction source to write two editor menus there. The owner ran them,
and only the printed values entered this repo. Nothing here describes code. Anything that cites this record stays
at `[P]` until a shipped-game reading agrees.

The reconstruction's drag-cube file has been the reference install's since 2026-10-12 (`OBS-2026-10-11` §4.8
extension), so the part cubes here are the reference cubes.

## 1. Terrain height on a grid

Data: `data/OBS-2026-10-14-terrain-grid.csv` (columns `set, lat, lon, altitude_m, sea, heightmap_m, detail_m,
check_m`) and `data/OBS-2026-10-14-terrain-grid-mods.csv` (the height each terrain layer adds).

- **Points.** `grid5`: lat −60…60, lon −180…175, 5° steps, 1,800 points. `meridian0`: lon 0, lat −80…80, 0.5°
  steps, 321 points. Each height is read at the exact coordinate, with no local-extremum search.
- **Sea.** The sea floor is reported as a negative altitude, and `sea` flags it: 973 of 1,800 grid points and 209
  of 321 meridian points.
- **Split check.** Adding up the per-layer heights reproduces the altitude to 0.000 m at all 2,121 points.

| Set | altitude min / max (m) | elevation-map layer min / max | all other layers min / max |
|---|---|---|---|
| grid5 | −1,258.4 / **4,512.6** (−35, 85) | −1,460.8 / 2,952.7 | −69.2 / 1,924.5 |
| meridian0 | −1,231.9 / 3,569.0 (−57.5, 0) | −1,402.0 / 2,554.5 | 86.4 / 1,373.1 |

Layers that change height anywhere among the 2,121 points (54 layers in total; all others add 0 everywhere):

| Layer (neutral label) | min / max (m) | non-zero at |
|---|---|---|
| `heightmap_m`: the elevation map | −1,460.8 / 2,952.7 | 2,121 |
| `ridged_noise_m` | −261.9 / 233.9 | 2,114 |
| `simplex_abs_noise_m` | 86.0 / 409.5 | 2,121 |
| `noise_vs_height_curve_m`: noise scaled by height | −1.2 / 1,826.7 | 1,993 |
| `landclass_ocean_m` | 0 / 1,173.2 | 21 |
| `home_facility_decal_m` | −95.1 / 0 | 2 |

Reading `[P]`: the procedural layers are not small. On the grid they add up to about 1.9 km on top of the
elevation map, and the noise-vs-height layer grows where the map is already high. That explains the gap between
an elevation-map-only peak of about 3.5 km and the 6.7 km summits. The grid's highest point, 4.5 km, is not a
summit, because grid points miss peaks.

## 2. Lone-part body lift and drag vs AoA

Data: `data/OBS-2026-10-14-body-lift-aoa.csv`.

- **Condition.** 500 m, 100 m/s; q 5,300.0 Pa, Mach 0.2837, temperature offset 25.09 K.
- **Geometry.** The nose is the part's +Y axis, pitched `aoa_deg` away from the oncoming flow. Lift is the force
  normal to the flow in the pitch plane, positive towards the side the nose is pitched to.
- **Cubes and multipliers.** Every part used its drag cube, and every part's body-lift multiplier is 1. The
  out-of-plane force is 0 in all 25 readings.

| Part | lift N at AoA 0 / 3 / 7 / 10 / 15 | drag N at AoA 0 / 3 / 7 / 10 / 15 |
|---|---|---|
| `pointyNoseConeB` | 0 / 79.4 / 381.6 / 694.4 / 1,236.5 | 2,836.5 / 2,944.5 / 3,076.6 / 3,166.3 / 3,297.2 |
| `solidBooster1-1` | 0 / 681.1 / 3,579.8 / 7,015.9 / 14,372.8 | 4,368.4 / 5,748.8 / 7,568.5 / 8,913.0 / 11,104.0 |
| `fuelTank` (control) | 0 / 149.1 / 710.3 / 1,281.0 / 2,238.4 | 4,847.0 / 5,117.2 / 5,456.8 / 5,695.2 / 6,059.3 |
| `mk1pod.v2` (short, blunt) | 0 / 58.4 / 266.6 / 461.7 / 734.7 | 2,991.3 / 3,069.8 / 3,161.8 / 3,221.2 / 3,301.1 |
| `fuelTank.long` (long, thin) | 0 / 308.4 / 1,572.4 / 3,008.9 / 5,910.6 | 5,070.3 / 5,627.6 / 6,348.6 / 6,871.0 / 7,702.3 |

**Consistency with `OBS-2026-10-11` §4.9 (reference-cube rows, 100 m/s):** at AoA 0 and 7 these agree to within
0.6 % (drag and lift). The fuel tank reads 4,847 vs 4,841 drag at AoA 0, and 5,456.8 / 710.3 vs 5,450 / 709 at
AoA 7. The nose cone and booster agree to the same tolerance. The run reproduces the earlier setup.

Reading `[H]`: lift is not linear in AoA for any part. From 3° to 15° it grows roughly with AoA² on the long
parts (`solidBooster1-1` ×21, `fuelTank.long` ×19) and more slowly on the blunt ones (pod ×12.6). So a fit needs
a shape-dependent AoA term, not just one scale per part.
