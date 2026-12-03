# 2094: sky flicker after lift-off (a cloud layer's facets crossed by the camera)

**Status:** done. The owner's flicker was the sort tie of the third pass (the camera decided whether the clouds or the sky's light drew on top); the owner confirmed the fix in the game (2026-11-28: "Fixed, merge it"). The first pass's cloud fade at the 4 km layer is kept. Merged into the mod branch `experimental-native-modssupport`.

**Owner report (2026-11-28):** "there is some atmosphere/sky flickering just after taking off" (save `test3`, every mod on, native host, the craft `launch.craft`).

## Problem

No number in the sky pipeline jumps in the first minute of the owner's flight. The one thing that did is the cloud layer the visual mod's config gives Kerbin (4,000 m).

## Method

`PERIAPSIS_SKY_TRACE=<file>` (new, `godot/Scripts/Harness/Effects/SkyTrace.cs`, called from `Boot.UpdateSky`) writes one line per drawn frame: the camera's near and far, the craft's distance from
the focus body, the sky brightness, star exposure, sun level, ambient energy, the haze globals, which shells are visible, whether the far globe and the terrain are shown and how many chunks, and the mean colour
of two patches of sky that no flight panel covers (at 1152 x 648; the first version sampled the HUD, whose numbers change every frame, and measured that). `PERIAPSIS_SKY_TRACE_SHOTS=a,b` saves the
frames' pictures and the amplified difference to the frame before. Runs: harness `launch` (30 and 50 s) and `physics-rate -rate-script launch` (the player's loop: real frame times, the blend between ticks),
default quality, FSR 1 and FSR 2.2 at 0.67; stock install with `-mods none`, and the owner's modded install with all 58 mods and the owner's craft (a copy), `PERIAPSIS_MODHOST_NATIVE=1`.

## Findings

- Every sky number is smooth frame to frame, stock and modded, in both loops: the largest frame step of the sky brightness is 8.6e-5, of the haze opacity 9.4e-5, of the camera's near and far none (0.05, 1e9). The
  shells' visibility never changes (Kerbin only); the far globe and the terrain do not toggle after the first 21 frames of chunk building.
- The sky patches are steady too (largest frame step 0.0014 in a 0..1 colour) with FSR 1; with FSR 2.2 at 0.67 the mean step is 3e-4 (stock 8e-6 with FSR 1), not visible.
- **One discontinuity, modded only:** at 3,956 m the sky patch drops by 17 % in one frame (red 0.2545 to 0.2138; the step of the horizon patch is 0.0256) and the difference picture shows a bright line along the horizon.
  Kerbin's cloud layer (`BoulderCo/Atmosphere/clouds.cfg`, `altitude = 4000`) is a sphere shell of 256 x 128 facets (`BodyOverlayNodes`): on a 600 km body a facet face lies up to 600,000 x (1 - cos(pi / 256)) = 45 m under the
  layer's radius, and 4,000 - 45 = 3,955 m is where the camera went through. A camera that moves sideways over the facets, or hovers there, crosses it back and forth.

## Cause

The cloud layer is drawn with both faces, so the camera going through the layer's facets changes what the whole upper sky is made of (the layer's underside against the sky behind it) in one frame, and the facet
edges decide where. The original game's 2D layers fade with the camera's distance from them.

## Change

`BodyOverlayNodes`: the cloud shader takes `camera_radius`, `layer_radius` and `fade_metres`, and multiplies the layer's alpha by `smoothstep(0, fade_metres, |camera_radius - layer_radius|)`; `FadeMetres = 600` [H].
`Update(..., cameraGlobal)` writes the camera's radius when it moved by more than 1 cm, held within twice the fade distance of the layer (a far body's layers are not rewritten every frame); `BodyNodes.Update` passes
the camera, the map passes none (its camera is never near: no fade). No change to the layer's look above 600 m from it.

## Outcome

Same run (`launch`, 50 s, owner's craft, all mods), the sky patches' largest frame step: before 0.0407 (patch 1) and 0.0256 (patch 2), both at frame 1015, 3,956 m; after 0.0014 and 0.0040, at 776 and 968 (the
fade itself: 0.0004 to 0.004 a frame between 3,400 and 4,600 m). The 17 % step is gone.

## Open

- **Not confirmed as what the owner saw.** It is the only discontinuity found in the sky in 30 to 50 s of flight; the owner reached "just after taking off" in his own time and camera, and a flicker at lower altitudes
  or with the camera turned toward the sun or the horizon was not measured. If it still flickers, run his flight with `PERIAPSIS_SKY_TRACE` and `PERIAPSIS_SKY_TRACE_SHOTS` and send the file.
- The cloud shader's detail fade reads `length(VERTEX)` (the shell's own radius, 604 km) times `_DetailDist`, which is a constant 1.2 and clamps to 1: the detail texture is never drawn. It was meant to be the
  distance from the camera. Not changed here (it would change the clouds' look everywhere).
- The 600 m fade distance is a choice; the mod's volumetric layer (not drawn) is what the original shows inside the layer.

## Second pass: the first 15 s after lift-off (owner, 2026-11-28: "straight off the pad, just a few seconds in")

The 4 km cloud crossing is not what the owner sees (he sees it in the first seconds, under 300 m). The picture itself was measured this time, not the sky's inputs.

**Method.** `PERIAPSIS_SKY_TRACE_DIFF=1` (with `PERIAPSIS_SKY_TRACE`) adds `<trace>.diff.csv`: for every drawn frame, per cell of an 8 x 6 grid, the mean absolute colour difference to the frame before (`d1`) and to the frame two
before (`d2`, 0..255), and `osc`: the number of pixels that moved away from the frame before by over 20 and are back within 10 of the frame two before (a pixel that flips and flips back, which is what a flicker is; a
steady motion has a large `d2`). `PERIAPSIS_SKY_TRACE_SHOTS=a,b` now also saves `sky-osc-<n>.png` (the flipping pixels in red). The trace also holds the frame's time, the craft's height with 4 decimals and where the
vessel root and the focus body's centre are in the camera's axes. Runs: `-harness physics-rate -rate-script launch` (the player's loop), the owner's `launch.craft` (a copy of the test3 one), `-site pad`, 10 to 20 s, stock install
with `-mods none` and the modded install with the test3 mod set and `PERIAPSIS_MODHOST_NATIVE=1`; quality 1 and 2, capped at 30 fps and uncapped (60 to 100 fps), sun at the default (about 40 degrees, the owner's time of day), 5 and 3.

**Findings (nothing in the sky flickers).**
- Sky cells (rows 0 and 1 of the grid, outside the panels): mean `d1` 0.00 to 0.05 (of 255), no frame above 0.4 outside the HUD text cells; `osc` 0 to 7 pixels a frame in every run, stock and modded, sun 40, 5 and 3 degrees.
  No cell anywhere has a back-and-forth step in the sky or at the horizon line; the sky's inputs (brightness, haze, sun level, camera axes) have largest frame steps of 1e-4 or less (steps.awk-style scan of the trace).
- The camera and the drawn world move smoothly: the vessel root stays at (0, 0, -30) m of the camera to 1e-4 and the focus body moves by 0.083 to 0.090 m a frame (8.7 m/s at 100 fps) with no step that is not a late frame's own time. The render blend
  between the 30 Hz ticks is not a source (`tick-smooth` passes with 0 speed step at 30, 60 and uncapped).
- The only thing that flips pixels is thin, high-contrast lines on the ground under the moving camera (the runway's dashes and edges, the pad's ring, grass noise): 400 to 1,000 pixels a frame of 663,000 in the first 7 s,
  60 afterwards (the camera is above about 300 m then). The default settings have no anti-aliasing (`msaa 0`, upscaler FSR 1 at scale 1), so those lines shimmer; the sky does not.
- The Kopernicus warning window (a `TypeInitializationException` in `Kopernicus.Templates` and `PQS.relativeTargetPosition` missing in the native host; modded runs, frames 0 to the end) is on screen over the flight in the modded
  runs and is not a sky effect, but it is a native-host gap in the owner's mod set worth knowing about.

**Not reproduced.** In 12 runs the sky and atmosphere do not flicker in the first 15 s with the harness camera, either install. Not measured: the owner's own camera (orbit 96 m, pitch 17, yaw -151 in his `camera.cfg`) and his play
(a pitch-over, his display settings and resolution, FSR 2.2, a monitor refresh above the frame rate). If it still flickers: run his flight with `PERIAPSIS_SKY_TRACE=<file> PERIAPSIS_SKY_TRACE_DIFF=1` and send the two files, or
say which part of the picture (horizon line, ground lines, the whole sky, the plume) flickers, and whether it goes away with the anti-aliasing setting on (`msaa`).

## Third pass: the sky switches with the camera (owner, 2026-11-28; every graphics preset)

The owner's report was different from what the earlier passes looked for: on the pad, moving the camera (zoom, orbit) switches the sky between a greyer, warmer state with heavy cloud and a bluer one with clean cloud.
That is why the 30 m-orbit launch runs never saw it.

**Reproduced.** `PERIAPSIS_SKY_SWEEP=dist|yaw|pitch` (in `SkyTrace`, with `PERIAPSIS_SKY_TRACE`) moves the flight camera's orbit every frame (distance 10 to 300 m on a log scale and back, yaw one turn, pitch -50 to 80). `-harness pad-idle`
with the owner's mod set (native host, EVE cloud layers), `PERIAPSIS_HUD=off`, distance sweep: the sky patches of the trace step between two states, p3 green 0.5512 and 0.5767 (about 4.5 %, the owner's two colours), 27 and 117
steps over 0.008 in two runs, largest 0.039 and 0.040, at different distances in each run and with no step back at the same distance on the way in (so not a threshold of the distance: a tie that the camera's position decides). The
sky's scalar inputs (brightness, haze, sun level, camera near/far) do not move in the sweep.

**Cause.** The atmosphere's sky shell (additive), every cloud layer (blend_mix) and the city lights (additive) are spheres around the body's centre, so Godot, which sorts transparent objects by the distance from the camera to the middle of their
bounds, saw equal keys and drew them in an order that float noise in the camera's position decided: the clouds over the sky or the sky's additive light over the clouds (heavier, greyer clouds and haze against a bluer sky). No render priority was set anywhere.

**Change.** An explicit order, far to near, by `RenderPriority`: the sky shell -100 (`BodyOverlayNodes.SkyShellPriority`), the cloud layers -50 for the ground up to -90 for 40 km (`CloudPriority`: a higher layer first), the lights -40.

**Outcome.** Same sweep, patch steps over 0.008 / largest step: before 27 / 0.0386 and 117 / 0.0403 (two runs), after 0 / 0.005 (346 frames). Not verified: the yaw and pitch sweeps against the fix (their patches see different content as the
camera turns, so the patch trace cannot tell a switch from a turn; the same sorting tie applies to them), a stock install (it has no cloud layer). The owner confirmed the fix on their own screen (2026-11-28: "Fixed").
