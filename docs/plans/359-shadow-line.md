# 359 - Shadow line across the ground (Godot head)

**Status:** PARTLY DONE (2026-10-19). Branch `359-shadow-line`. One real defect found and fixed (the two-cascade mode); the owner's exact scene (chase camera over land, facing the sun) was **not** reproduced, see "Not reproduced".

## Owner report

Flying the Aeris 4A low over terrain west of the space centre, a dark line parallel to the bottom edge of the screen follows the camera and the ground beyond it is darker; gone with shadows off. Later detail: it is over terrain in general, the craft flies away from the sun and the chase camera looks back at the sun.

## Finding

Harness `bodylook` (a free camera at a point, no craft) rendered with shadows off and on, rows of the picture compared (mean over the middle columns), `-shadow-distance D`, one view (1500 m up, 15 degrees down, sea):

| Mode | Dark row (mean luminance change, of 255) | Where |
|---|---|---|
| Low and Medium (two cascades), D = 5 km | -10.3 | row 364: about twice D from the camera, parallel to the screen bottom |
| same, D = 2 / 3 / 10 / 20 km | -8.1 / -9.5 / -7.5 / -2.0 | the row moves with D (541, 442, 308, 284) |
| two cascades, fade start 0.95 / 1.0 | -25.4 / -47.5 | deeper the later the fade starts |
| two cascades, fade start 0.7 | -1.6 | |
| two cascades, blend splits off | none | |
| High (four cascades), D = 3 / 5 / 20 km, views 150 to 8000 m | 0.0 | none |
| four cascades forced at Low | 0.0 | none |

It does not depend on the first split, the atlas size or the filter (Low and Medium give the same number), on the planet and moon spheres casting (set not to cast, same), or on the space centre's meshes (hidden, same). So it is Godot's two-split mode at the end of the shadow range, not an edge we can move by tuning splits. The terrain, water and craft do not matter to it; the terrain itself casts no shadow (`TerrainNodes`, CastShadow Off).

## Change

- `SunLight`: always `Parallel4Splits`. The fixed reaches of plan 329 (40 m, 200 m, 2 km, the rest) apply at every level; the profile's cascade count (2 for Low and Medium) stays the shared table's value and is what `Cascades` reports. For those profiles the directional atlas is doubled (Low 2048, Medium 4096) so each of the four tiles has the size the profile's two tiles had.
- `BodyNodes`: the body spheres no longer cast shadows (the light never cast a planet's shadow, plan 283; a visible sphere in orbit was a stray caster).
- Harness: `-shadow-distance <m>`, `-look-heading <deg>` (compass, with `-look-lat/-look-lon`, sun due east) and `-look-real-sun 1` for `bodylook`. `-shadow-debug` (Godot's cascade colours) was tried and does nothing here: the debug draw does not reach our custom terrain shader.

## Verification

- The dark row at the same view after the change: Low D = 3 / 5 / 20 km: -0.3 / -0.1 / -0.1; Medium D = 5 km: 0.0 (before: -9.5 / -10.3 / -2.0 / the same).
- `shadows` scenario (`-site pad`), luminance ratio under shadows over lit, 0.88 = present. Low before: 2 m 0.40, 10 m 0.40, 50 m 0.43, 200 m 1.00 (absent, as before), 1500 m at 20 km 1.00 (absent); after: 0.41, 0.41, 0.72, 0.98 (absent, as before), 1500 m at 20 km 0.37 (present), 6 km at 20 km 0.72. High unchanged: 0.38 at 2 m and 10 m at both 3 km and 20 km (crisp, plan 329), all cases pass.
- Cost: Low and Medium now render four cascades instead of two (most empty beyond the first 200 m) and a larger atlas. Not measured on a weak GPU; if it matters, the lever is the atlas doubling.

## Not reproduced

The owner's view over land, facing the sun. `bodylook` over land (flat and mountains, real sun and made-up sun, heights 100 m to 2.5 km, Low and High, 5 km) shows no difference between shadows off and on, because nothing casts onto the terrain there: the terrain casts no shadow, and a craft's shadow falls toward a camera that looks at the sun, behind or under the camera. A debug landing of the real craft at the mountains did not move the harness's craft (the harness holds it on the pad), so the real chase view could not be run. If the line remains after this change at High (four cascades, which showed nothing in any test here), the next step is a flight capture at the owner's settings and a look at the water and land shaders' handling of the shadow term; ask the owner whether it is Low or Medium.
