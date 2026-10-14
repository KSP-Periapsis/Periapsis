# Backlog — terrain procedural detail

**Goal:** the home body's mountains reach their real heights (over 6.7 km), and terrain has the reference's large-scale
relief on top of the elevation map.

**Diagnosis so far (plan 238, 2026-10-14):**
- The elevation-map scale is right: A = 5,000.7, B = −1,499.4, R² = 0.9986 against the reference's map layer at 2,121
  points (`docs/observations/OBS-2026-10-14-terrain-grid-and-body-lift-reconstruction.md`).
- Detail (all other terrain layers, `detail_m` in `data/OBS-2026-10-14-terrain-grid.csv`) adds a mean of +278 m
  (sd 143 m) and up to +1,925 m on the peaks.
- Height-only models explain at most 42 % of the detail, so it depends on position.
- Per-layer values are in `-mods.csv`: one noise layer that grows with map height supplies most of it (up to +1,827 m).

**Next:** design a position-dependent noise layer of this project's own, fitted to the per-layer statistics, applied
in the terrain mesher and the elevation sampler alike. Keep the launch site pinned. Map only: rms 313 m against the
reference; a constant +278 m alone: 143 m.
