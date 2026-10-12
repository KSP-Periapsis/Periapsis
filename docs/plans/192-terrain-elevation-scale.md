# 192-terrain-elevation-scale.md — Fit the home body's elevation scale to reference altitudes

**Status:** DONE (2026-10-12), inconclusive. Measured; no scale change. The entry stays open with a sharper request.
**Branch:** `192-terrain-elevation-scale`
**Fixes:** nothing; updates known-bugs "Terrain elevation scale is short by roughly 2×".
**Evidence:** `docs/observations/OBS-2026-10-12-reference-readings-reconstruction.md` item 6 (`[P]`).

## Reference points (terrain altitude, m)

| lat | lon | altitude |
|---|---|---|
| 61.5996 | 46.3308 | 6,767.83 (highest) |
| 61.6130 | 46.1143 | 6,602.99 |
| −74.4001 | −17.5425 | 6,583.41 |
| −6.5940 | 113.6160 | 6,438.37 |
| −74.2500 | −52.5500 | 3.47 |
| −0.0972 | −74.5577 | 64.78 (launch-site area) |
| 0.0000 | 0.0000 | −846.72 (sea floor) |

## M1 — measure

A corpus-gated test or tool reads the home body's elevation map through the existing reader
(`data/Scene/BodyElevationSampler.cs` and its map catalogue) and reports, for each point: the raw byte value (with the
bilinear sample and the 4 neighbouring texels), the pixel coordinates, and the altitude our current formula gives.
Also report the map's dimensions, the lat/lon to pixel convention used, and the formula constants `A`, `B` and the
sea-level correction.

## M2 — fit (parent)

Fit metres = A·byte + B (least squares). Check the residuals, and check whether the lat/lon convention needs an offset
(the launch-site point is a strong check: the site sits where Periapsis already places it). A good fit (residuals
small next to one byte step) replaces the constants and probably makes the plan 059 sea-level shim unnecessary. If
the residuals are large, the reference includes procedural detail the map lacks: record that and fit the best
envelope.

## Outcome (M1 measured, M2 fit attempted)

`TerrainScaleMeasureTests` (corpus-gated, prints only): map `kerbin_height_new` 4096×2048, `elevLon = 90° − lon`,
`v = 0.5 + lat/π`, Mitchell filter, `A = 5000`, `B = −1500` (0 m at byte 76.5), plus a 225.49 m land shift set by the Unity
loader (plan 059).

| Point | Bilinear byte | Reference m | Ours m (with shift) |
|---|---|---|---|
| summit 61.5996, 46.3308 | 255 (saturated) | 6,767.83 | 3,725 |
| summit 61.6130, 46.1143 | 255 (saturated) | 6,602.99 | 3,725 |
| summit −74.4001, −17.5425 | 205.8 | 6,583.41 | 2,757 |
| summit −6.5940, 113.6160 | 209.8 | 6,438.37 | 2,834 |
| near sea level −74.25, −52.55 | 70.3 | 3.47 | 104 |
| launch site −0.0972, −74.5577 | 38.4 (decal plateau) | 64.78 | 64.78 |
| sea floor 0, 0 | 21.5 | −846.72 | −854 |

Fit: none. Through the two low points the slope is 17.4 m/byte; the summits need ~47 m/byte. Of the two non-saturated
summits the higher byte is the lower altitude. Through the saturated maximum (255 ≈ 6.7 km) and the sea floor, the
line misses the near-sea-level point by +740 m. The summits are refined local maxima, so they carry surface detail the
map cannot encode; a curve fitted to them would encode that detail into the scale. Kept: the sea floor (−854 vs −847 m)
and the launch site agree already. The known-bugs entry now asks for an unrefined regular grid.
