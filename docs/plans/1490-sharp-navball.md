# Plan 1490: a sharp navball (drawn at the screen's size, with a map this head draws)

**Branch:** `1490-sharp-navball`. **Status:** implemented (owner approved on 2026-11-06).

## Goal

The owner reported the navball is very blurry. Two causes, both measured before the change:

1. The install's colour map (`Squad/Props/NavBall/model002.dds`) is 512 x 256 and DXT-compressed: about 256 texels across the visible hemisphere.
2. `NavballView` rendered the ball into a `SubViewport` sized to the *unscaled* ball and let a `SubViewportContainer` stretch it; plan 436's `SetUserScale` and the window's content scale (the player's UI scale) then enlarged the finished picture. The ball material used `LinearWithMipmaps` without anisotropy.

## Owner decisions (2026-11-06)

- Render the ball viewport at its final size on screen (ball pixels x the control's scale x the window's stretch), not scale a finished image; anisotropic filtering on the ball material.
- Generate our own colour map at startup (2048 x 1024, uncompressed, mipmapped), in the original's visual style but drawn by us: **clean-room, the install's texture is not copied or traced**. The two base colours may be sampled from the install's map at run time so the look matches; its layout is not used.
- Same UV mapping as the ball mesh, so the markers and the orientation stay right (verified with the harness).
- Generated once, cached; no per-frame work.
- Settings > Interface option **Navball picture: Sharp (drawn by Periapsis) / Original texture**, default sharp, text in all 7 languages.

## Design

- `sim/Presentation/NavballTextureGenerator.cs` (pure, no engine types): `Generate(width, height, palette)` returns RGBA8. Sky half above the horizon, ground half below, a horizon line, a pitch ladder (a line every 10 degrees, long and heavier every 30, numbers at 20 to 70 on the long lines and on the four cardinal meridians), heading ticks every 10 and every 30 degrees with the heading numbers under the horizon and the cardinal letters above it (N in a red), a ring and a cap on each pole. Text is our own stroke font (digits, N, E, S, W as polylines), anti-aliased by distance to the stroke; a line on the map is as long on the sphere at any latitude (widened by 1 / cos, capped).
- `UvOfDirection`: the mesh's texture-coordinate rule, measured from the ball mesh's own vertices (a harness probe printed position and UV of every seventh vertex): **u = atan2(x, -z) / 2 pi, v = 0.5 + asin(y) / pi** in the mesh's display-frame coordinates, with row 0 of the image at v = 0 (the nadir pole) and the sky pole in the last row. Ball-local axes are the frame-local ones (east, up, north), so the ribbon prints heading H at longitude 180 - H (`HeadingSign` -1, `HeadingOffsetDegrees` 180) and text is laid right to left in u so it reads left to right from outside.
- `godot/Scripts/Ui/NavballSharpMap.cs`: samples the sky and ground colours (mean of the 8 rows next to each pole of the install's map, decompressed on a copy), then draws the map and its mipmaps on a worker thread (about 60 ms; no frame waits for it). `NavballAssets.Sharp` owns it, one per process; the texture is created on the main thread when the view asks and the image is ready, and until then the original shows.
- `NavballView`: `Sharp` property (the setting, polled by `Hud.ApplyNavballPrefs` with the rest), anisotropic 16x in the viewport and `LinearWithMipmapsAnisotropic` on the ball material, and `UpdateBallResolution`: every refresh the viewport size is `logical side x (control's global scale x the viewport's final transform scale)`, resized only when the answer changes; a `TextureRect` shows it 1:1. `MarkerOffsetPixels` divides by the pixel scale so the logical numbers stay the same.
- Setting: `SettingsService.NavballSharp` (head key `navballSharp`, default on). `PERIAPSIS_NAVBALL_STYLE=original|sharp` forces one for a harness run.
- Strings: `#PERI_set_navball_style`, `_style_sharp`, `_style_original` in all seven files.

## Harness

`-harness navball -site pad` with `PERIAPSIS_NAVBALL_LOOK=1` (`NavballCheck.Look.cs`): after the pad checks it puts six attitudes on the ball as a preview (`NavballView.PreviewAttitude`: level heading 090, level 000, pitch 45 at 090, pitch 80 at 300, pitch -30 at 200, inverted at 090), photographs the screen and the navball crop for each, and checks that the map read at the reticle (ball-local direction under it through `UvOfDirection`) is the heading and pitch `NavReference.HeadingPitchRoll` gives for the same attitude (0.6 degree). Run at `--resolution 1920x1080`, with the UI scale 1.5 through a settings file (`"Ui": {"UiScale": 1.5}`), with `PERIAPSIS_NAVBALL_STYLE` `original` and `sharp`.

## Out of scope

The marker sprites (prograde and the rest) keep their 48 px textures; they are drawn at the ball's viewport size and were not the complaint. The rest of the HUD's scaling is unchanged.

## Outcome

See the end of this file (filled in when merged).

### Outcome (2026-11-06)

- Ball viewport at screen size: UI 100 % 218 px (ball 190 px on screen), UI 150 % 327 px (285 px), ratio 0.998 both; before, it was fixed at the design size and enlarged.
- Generated map 2048 x 1024, worker thread 60.6 ms; quick tier `Passed!` Data 1250 and Sim 5673 (3 skipped), 11 new tests; build 0 warnings (solution and `godot/`, `--no-incremental`).
- Harness `navball -site pad` with `PERIAPSIS_NAVBALL_LOOK=1`, 1920 x 1080, six attitudes each, printed heading and pitch under the reticle equal to `HeadingPitchRoll` (error 0 degrees) in all four runs. Pictures in the run folders `f-sharp-100`, `f-sharp-150`, `f-orig-100`, `f-orig-150` under the agent's out folder.
- The pad check's `rimFitOk` is false on `origin/main` as well (the marker rim arrow rules of plans 327 and 647); not touched here.
- The generated map has fewer numbers than the original's ladder (labels at 20 to 70 on the long lines and the four cardinal meridians) and no radial meridian lines: a deliberate, calmer look at the cost of density. Tunable constants are at the top of the generator.
