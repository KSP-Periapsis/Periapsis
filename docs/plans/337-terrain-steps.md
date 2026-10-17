# 337 - Terraces on open ground west of the space centre; HUD coordinates

**Status:** DONE (2026-10-17). Branch `337-terrain-steps`. Godot head and shared `data/`, `sim/` (Unity frozen).

## 1. Terraces

**Symptom (owner).** Several steps about 2 m high with roughly 45 degree risers on open ground west-south-west of the space centre, before the hills. Plan 333 sampled only lines through the (flattened) centre and saw nothing.

**Method.** The shared sampler was dumped on a 3 m grid (1 km east to 6.2 km west, 3 km north and south of the flatten centre) and hill-shaded; sharp contour-like stair lines showed up between 2.5 km and 6 km from the site. A 1 m transect across one showed the height changing only where the decal blend weight changed. Ruled out: 8-bit height-map quantisation (the map is read with a cubic B-spline over 900 m texels; slope at most 0.02 where the decal is absent), nearest-neighbour lookup (none), detail noise (smooth, 10 km cells and up), the site flatten blend (smooth-step over 2.5 km), LOD mismatch (the harness `terrain` ray cast: drawn mesh equals the sampler to 0.000 m at the finest level; coarse levels only differ where the sampler itself is steep).

**Cause.** The space-centre decal (`LaunchSiteDecalBinding`, 1024 x 1024 image over a 7.5 km disc, 14.6 m per texel) blends the ground toward its 64.8 m plateau with weight `(255 - byte0) / 19`: about 19 levels, read bilinearly, so each level is a ramp one texel wide. The weight multiplies the gap between the natural ground and the plateau (20 to 120 m on this ground), so one level is 1 to 6 m of height over 3 to 15 m: terraces. A second fault in the same code: the image is square, the disc is a circle, and the weight is 0.16 where the circle ends, so the hard coverage cut was a 100 m wall on the 7.5 km circle.

Measured (sampler, 1 m spacing, bearings 0 to 180 degrees from the flatten centre, 5 degrees apart, 0.5 to 6 km out): before, largest 1 m change 101.2 m (the circle wall; the staircase itself reaches 3.0 m per metre in the 3 m grid, slope pctl 99.9 = 1.55); after, largest 0.575 m (natural slope, at bearing 15 degrees, 4.77 km) and largest change of slope between neighbouring metres 0.046 m. Grid max slope 3.24 to 0.31.

**Fix** (shared rule, so mesh and collision stay identical; `RenderInputsFingerprint` covers both constants so terrain caches rebuild):
- the weight image is blurred (three box passes of radius 4 texels, about 66 m) before it is read, so a level change spreads over tens of metres;
- the weight fades to 0 over the last 1,000 m of the disc (smooth step).
The levelled site (inner 2.5 km) and the blend band keep their rule; the spot at the pad moves not at all (harness: site centre 63.785 m, diff 0).

## 2. HUD coordinates

The orbit/thrust/attitude panel has two more rows: `LAT / LON` (degrees, north and east positive, `HudText.CoordinatesValue`) and `ABOVE TERRAIN` (height over the drawn terrain, not the sea-clamped radar altitude; `HudText.AboveTerrainValue`). The snapshot carries `LatitudeDegrees`, `LongitudeDegrees`, `AboveTerrainMetres`. Setting: Settings, Graphics, Overlay, **Flight coordinates** On/Off (`GodotGraphicsSettings.ShowCoordinates`, key `showCoordinates`, default on), applied at once.

## Verification

- `TerrainTerraces337Tests` fails on the old rule (101 m) and passes now (slope under 0.75 per metre, slope change under 0.15). `DecalTerraces337Tests`: a stepped image gives no steep weight ramp. `HudCoordinates337Tests`: texts, default on, round trip.
- Harness `terrain` (new `terraces` object, `TerraceCheck`: nine spots, 1 m rays down through the drawn mesh over 240 m, camera 2 m over the ground; held: drawn step under 0.75 m, gap to the sampler under 0.3 m). The six spots where the old rule was steepest (bearing 30 to 60 degrees at 3.5 to 4.5 km, found on the grid dump), before / after: largest drawn 1 m step 2.72, 2.15, 2.70, 2.09, 0.93 and 0.58 m became 0.28, 0.19, 0.18, 0.18, 0.08 and 0.06 m; drawn steps over 0.75 m per spot 27, 20, 31, 19, 6, 0 became 0; largest gap between mesh and sampler 5.4, 3.3, 5.1, 2.6, 1.9, 2.1 m became at most 0.05 m. The three spots west and south-west (1.75 to 3.6 km, inside the flat slab or its blend) were already smooth (0.003 m) and still are, so the owner's WSW location was on the slab edge, not the decal ramps; the steps found are north-west of the site. Height points unchanged (site 63.785, hill 399.191, sea floor -943.059 within 0.002), no cracks (0 and 0 pixels). Screenshots (scratchpad `h337/before3/out`, `after3/out`): the spots are at the shore, so the pictures show the sea; the numbers carry the evidence.
- Harness `hud-layout` passes with the two new rows (screenshot).
- Not done: Unity (frozen); the natural coast cliffs further out are untouched.
