# OBS-2026-10-12 — Round 3: supersonic per-part drag of the `Aeris 4A`; terrain altitude grid (reconstruction)

**Status:** items 3, 5a and 6 complete; 2b and 4 pending (flights / a further script run) — **⚠ reconstruction-sourced, read §0**
**Date of run:** 2026-10-12
**Observer:** the project owner ran the script; Claude wrote it and recorded the result
**Reference install:** **not the reference install** — the owner's decompiled reconstruction (Activity B), flight scene,
with the reference install's `PartDatabase.cfg` restored (`OBS-2026-10-12-reference-readings-reconstruction.md` §0).
**OS:** Windows 11

**Question id:** Periapsis reference requests round 3 (2026-10-12), items 3 and 6
**Cites / promotes into:** Periapsis known-bugs (transonic drag), terrain elevation scale

---

## 0. Provenance

Same waiver and arrangement as the other 2026-10-12 reconstruction records. Raw output:
`data/OBS-2026-10-12-round3-raw.txt` (every part, every Mach; the whole grid and both meridians).
**Confidence ceiling: `[P]`.**

## 1. Item 3 — drag on each part, `Aeris 4A`, 500 m, AoA 0

Forces evaluated for the stationary craft, flow along the cockpit axis, density 1.0578 kg/m³. "Body" = drag-cube drag;
"surface" = lifting-surface force. Every part is in the raw file; the largest, and the totals:

| Part | Mach 1.1 body / surface | Mach 1.5 | Mach 2.0 | Mach 2.5 |
|---|---|---|---|---|
| `deltaWing` (each) | 0 / 19,008 | 0 / 17,862 | 0 / 25,900 | 0 / 35,490 |
| `structuralWing` (each) | 0 / 9,355 | 0 / 8,735 | 0 / 12,648 | 0 / 17,326 |
| `RCSBlock.v2` (each of 4) | 6,787–6,863 / 0 | 11,099–11,141 / 0 | 13,832–14,038 / 0 | 20,839–21,329 / 0 |
| `R8winglet` (each) | 0 / 4,578 | 0 / 4,236 | 0 / 6,121 | 0 / 8,382 |
| `delta.small` | 0 / 4,480 | 0 / 4,108 | 0 / 5,925 | 0 / 8,109 |
| `elevon3` | 0 / 3,764 | 0 / 3,451 | 0 / 4,977 | 0 / 6,811 |
| `SurfAntenna` | 2,835 / 0 | 4,765 / 0 | 6,172 / 0 | 9,605 / 0 |
| `elevon2` (each) | 0 / 2,849–2,852 | 0 / 2,676–2,680 | 0 / 3,880–3,886 | 0 / 5,317–5,325 |
| `StandardCtrlSrf` (each) | 0 / 2,374–2,377 | 0 / 2,230–2,233 | 0 / 3,234–3,239 | 0 / 4,431–4,438 |
| `toroidalAerospike` | 1,514 / 0 | 1,864 / 0 | 1,868 / 0 | 2,340 / 0 |
| `turboFanEngine` (each) | 1,428–1,447 / 0 | 1,752–1,783 / 0 | 1,811–1,848 / 0 | 2,384–2,439 / 0 |
| `shockConeIntake` (each) | 867–868 / 0 | 1,192–1,193 / 0 | 1,231–1,232 / 0 | 1,580–1,582 / 0 |
| `Mark1Cockpit` | 641 / 0 | 817 / 0 | 862 / 0 | 1,166 / 0 |
| `MK1Fuselage` | 576 / 0 | 733 / 0 | 808 / 0 | 1,138 / 0 |
| **Total** | **42,299 / 84,558** | **65,327 / 79,017** | **79,258 / 114,441** | **117,501 / 156,775** |
| **Total drag** | **126,857** | **144,344** | **193,699** | **274,275** |

q 79,651 / 148,112 / 263,310 / 411,422 Pa. The four `RCSBlock.v2` are the largest body-drag parts at every Mach:
27,301 of 42,299 N (65 %) at Mach 1.1, 68 % at 1.5, 70 % at 2.0, 72 % at 2.5. Every lifting part has
zero body drag (as in `OBS-2026-10-11` §4.5). Body lift is below 0.5 kN on every part (largest: `RCSBlock.v2`
−120 / −204 / −324 / −453 N).

## 2. Item 6 — terrain altitude grid

`TerrainAltitude` sampled at plain grid points (no refinement), metres; below 0 = sea floor. Full table and both
meridians in the raw file.

- **5° grid**, latitude −90…90 × longitude −180…175: 2,664 points; maximum 4,917.4 m (−70°, −25°), minimum
  −1,258.4 m; 1,170 points below sea level.
- **Meridians every 0.5°** of latitude at longitude 0 and 46.3308 (the latter through the highest summit found in
  `OBS-2026-10-12-reference-readings-reconstruction` §4, 6,767.8 m at 61.5996°). The 0.5° samples along 46.3308 reach
  6,048.9 m at 61.5°.
- **Anomaly, exactly 30.0 m:** 444 of 2,664 points read exactly 30.0 m — all latitudes ≥ 85° and ≤ −85°, most of
  ±80°, and patches at ±70–75°. Values just above and below 30 m do occur elsewhere (7.3–28.4 and 32.0–59.4 m), so it
  is not a general floor; it is confined to the polar regions. Whether that is shipped behaviour (flat polar caps) or
  a reconstruction artefact is not determined here.
- The "height from the map alone, without procedural detail" was not attempted.

## 3. Item 5a — mounted `MK1Fuselage` on the `Aeris 4A`

Part-detail run (same arrangement), density ≈ 1.057 kg/m³. N; all lift is body lift (no lifting surface on this part).

| Case (m/s / AoA °) | Drag | Lift | q Pa |
|---|---|---|---|
| 100 / 0 | 306.9 | 0 | 5,287.3 |
| 100 / 7 | 944.8 | 889.5 | 5,287.3 |
| 160 / 0 | 660.8 | 0.1 | 13,535.4 |
| 160 / 7 | 2,052.9 | 2,277.2 | 13,535.4 |
| 256 / 0 | 1,486.5 | 0.2 | 34,650.7 |
| 256 / 7 | 4,795.6 | 5,829.7 | 34,650.7 |

Faces (shipped cube): area ±X 2.432, ±Y 1.213, ±Z 2.432 m²; drag ±X 0.7714, ±Y 0.9716, ±Z 0.7688. **Mounted: +Y area
after occlusion 0 and −Y 0.118 m²** (sides unoccluded), and the occluded faces' coefficients read **+Y 0, −Y 0.7081**
(stored 0.9716): partial occlusion lowers the face's coefficient as well as its area. Same run: both `shockConeIntake`
unchanged from `OBS-2026-10-11` §4.7 (299.5 N at 100 m/s nose-on); lone `shockConeIntake` and `asasmodule1-2`
unchanged.

## 4. Pending

- 2b (re-entry, SAS off) and 4 (top speed, intake air): flights with the recorder.
