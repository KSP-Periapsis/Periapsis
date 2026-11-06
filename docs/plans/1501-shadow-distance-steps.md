# Plan 1501: shadow distance moves in 500 m steps

**Branch:** `1501-shadow-distance-steps`. Task doc: `1501-shadow-distance-steps-task.md`.

## Problem

The Settings > Graphics shadow-distance slider gave any value to 10 m (owner: wants 500 m steps).

## Fix

`GraphicsSettings.ClampShadowDistance` now snaps to the nearest `ShadowDistanceStepMetres` (500 m) and clamps to 500..50000 m (the old minimum was 50 m). It is the one rule every path goes through: the property's `init` (so a loaded settings file is snapped), `SunLight.ShadowDistance`, and `SliderToShadowDistance`. The default 3000 m is already a step; presets do not set the distance. The slider in `SettingsGraphicsPage` keeps the shared square-root spacing but puts its handle back on the snapped position at every change, so the readout (whole metres) and the handle agree. `LookCheck`'s short pass uses 500 m.

## Outcome

`ShadowDistance_AlwaysSnapsToMultiplesOf500` (raw values, the property, 78 slider positions) and the updated mapping tests. `-harness settings-menu` still passes. 0 warnings.
