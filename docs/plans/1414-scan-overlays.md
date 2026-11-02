# Plan 1414: the scanned ground on the 3D map (S5 of plan 1400)

**Branch:** `1414-scansat-overlays`. **Task doc:** `1414-scan-overlays-task.md`. **Builds on:** 1402 (coverage), 1404 (big map picture), 685/689 (stock abundance overlay and the Overlays tool).

## 0. Provenance

What SCANsat shows (terrain, biome and resource drawn on the planet in map view, only where scanned) is from the plan 1400 investigation of the mod's published documentation and source, read as text `[P]`. The opacity (215 of 255) and the one-layer-at-a-time rule are our own `[H]`.

## 1. What was built

- `ScanMapRenderer.Draw(..., scannedAlpha)` (cells the layer did not cover are clear), `DrawOnSphere` (the same picture in the layout of the body's colour map: row 0 south, column = elevation longitude over 360 degrees), `FullCoverage`, `ScanMapBase.WrapDegrees`.
- `godot/Scripts/Map/MapView.ScanOverlay.cs`: a sphere on every body that has coverage for the layer on, textured with `DrawOnSphere` (720 x 360, nearest filter so a cell stays crisp). Rows in the rail's Overlays tool (`OverlayRegistry.Register`, group "Scanned ground"): altimetry, slope, biome, and one per resource of the body; one layer at a time. A resource layer switches the stock abundance overlay off while it is on and back on after (the "replaces the stock overlay" rule). A body surveyed from orbit (plan 685) shows the resource everywhere (the survey is a full scan).
- Cost: the ground of a body is built once on a worker (`ScanMapBase.Build`, 650 to 820 ms for Kerbin), the picture is redrawn on a worker only when the layer or the coverage signature changed (checked twice a second), the texture is updated only then.

## 2. Follow-ups

Per-layer opacity, a legend pill for the colour scales, hover readout on the sphere.
