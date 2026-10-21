# 471-fsr2-upscaler.md - an upscaler choice (Off, FSR 1, FSR 2.2) in the graphics settings (Godot head)

**Status:** DONE (2026-10-21). Branch `471-fsr2`.
**Fixes:** nothing is removed from `known-bugs.md`.

## Problem

The render scale always upscaled with FSR 1 (`DisplayApplier`: FSR below 1, bilinear at 1). The owner wants Godot's FSR 2.2 as an option, to be used with the AMD driver's upgrade path on top.

## What changed

- `GodotGraphicsSettings.Upscaler` (0 Off = bilinear, 1 FSR 1, 2 FSR 2.2; key `upscaler`, default 1 = the old behaviour). A preset does not touch it.
- Graphics page: "Upscaler" row (UiKit segmented) under "Render scale"; render scale now 50 / 59 / 67 / 77 / 100 % (FSR's Performance, Balanced, Quality, Ultra quality). The presets' scales are unchanged (Low 59, Medium 77, High 100), so every default is as before.
- `DisplayApplier.ApplyUpscaler`: under 1 the chosen upscaler runs; at 1 only FSR 2.2 runs (as antialiasing). FSR 2.2 also takes `TextureMipmapBias = log2(scale)` and switches multisampling off (the renderer takes no MSAA with it).
- Harness: `PERIAPSIS_TOUR_UPSCALE=1 -harness tour` measures native, FSR 1 at 67 % and FSR 2.2 at 67 % alternating (`PERIAPSIS_AB_REPS` rounds) in the hub and on the pad, with a still and a turning-camera picture of each (`up-<hub|flight>-<config>[-moving].png`, `upscaleSummary` in the JSON).

## Measurement (Medium, 1920x1080, GPU ms of the renderer, mean of 3 alternating rounds, integrated GPU shared with other work)

| | native | FSR 1 67 % | FSR 2.2 67 % |
|---|---|---|---|
| hub | 35.2 (1.00) | 21.9 (0.62) | 31.5 (0.89) |
| flight on the pad | 13.7 (1.00) | 10.2 (0.74) | 15.7 (1.14) |

FSR 2.2 costs about 2.5x what FSR 1 does here (hub: +9.6 ms over FSR 1; on the pad it is 14 % slower than native). On this GPU FSR 2.2 at 67 % saves little; it is for the antialiasing and the sharper picture, not for speed. Within one run only the ratios mean anything.

## Motion vectors and ghosting

Checked by eye in the turning-camera pictures (hub and pad): no ghosting or smearing seen on terrain, buildings, the craft, flag or sky. Not exercised (left): the transparent and additive effects (plumes, smoke, haze/atmosphere shells, water blend, decals, orbit lines) write no motion vectors and Godot's FSR 2.2 takes no reactive mask, so they can trail when moving fast; a large-scale space view (atmosphere shells, globes, stars) and the map view were not photographed. Godot has no after-upscale pass for them, so the only cheap fix would be a separate viewport, not done. Plan 473 photographed orbit, map, launch plume and smoke and the coast: only the map's orbit ribbons broke up (fixed by drawing the map with FSR 1); the 600-part frame cost is there too.

## Tests

`GraphicsQualityRulesTests.Upscaler_...` (default, round trip, clamp, a preset keeps it). Builds: sim net8.0 and netstandard2.1, godot.
