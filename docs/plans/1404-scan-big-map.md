# Plan 1404: the big scan map window (S4 of plan 1400)

**Branch:** `1404-scan-big-map`. **Task doc:** `1404-scan-big-map-task.md`. **Builds on:** 1402 (coverage model and query API), 685 (abundance field), 210 (biome maps).
**Does not touch:** `sim/Contracts` (1399), module animation state (1403).

## 0. Provenance

Look and behaviour of the SCANsat big map: `[P]`, the mod's published source read as text (never a binary), 2026-11-02: `SCANsat/SCAN_Map/SCANmap.cs` (https://raw.githubusercontent.com/S-C-A-N/SCANsat/dev/SCANsat/SCAN_Map/SCANmap.cs: height palette lookup with a separate grey table for low-resolution altimetry, biome colour lookup, resource min-to-max colour blend, unscanned fill grey or clear, grid lattice every 30 degrees drawn white with black edges) and `SCAN_Palettes/FixedColorPalettes.cs`. The palettes themselves, the slope ramp and the dark unscanned colour are our own `[H]`.

## 1. What was built

- `sim/Scanning/ScanBigMap.cs`: `ScanMapSources` (terrain height, biome colour, resources as delegates), `ScanMapBase` (the ground of a body sampled once at 720 x 360, two pixels to a one-degree scan cell: heights, slopes from the heights, biome colours, one raster per resource), `ScanMapCoverage` (snapshots of the five maps of a body; `Signature` = sum of their cell counts, which only grows), `ScanMapPalette`, `ScanMapRenderer.Draw` (the scanned cells of a layer as RGBA, unscanned dark). Layers: altimetry (colour where the hi-res scan covers, grey where only the lo-res does, as the mod's grey table), slope (hi-res altimetry), biome (biome scan), resource (lo- or hi-res resource scan).
- `ScanCoverage.Clone` (a snapshot the worker reads while the session keeps scanning).
- `sim/Presentation/DemoFreePlaySession.ScanMap.cs`: `ScanMapBodies`, `ScanMapDefaultBody`, `ScanMapSourcesFor` (elevation sampler, biome catalogue, abundance field; resources the body has), `ScanMapVessels` (geodetic degrees), `ScanGroundTrack` (the controlled vessel's Kepler ground track for one orbit, body rotation included).
- `godot/Scripts/Ui/ScanMapWindow.cs`: `ScanMapWindow` (movable window, key `scanmap`, kit title bar and style; body chooser, layer buttons, resource chooser, coverage line from `ScanPercent`) and `ScanMapCanvas` (picture, 30-degree grid with labels, ground track, vessel markers; wheel zoom to 16x, drag pan).
- Opened from the tool rail (`ToolRail.ScanMapId`, "Scan map", flight and map view) and from a top-bar button in the tracking station (`TrackingStationView.BindScanMap`).
- Geodetic longitude is `90 - elevation longitude` (docs/17); the scan cell index stays in the elevation convention the session scans in, so the map converts per column.

## 2. Performance

The ground of a body is built once on a worker thread (`Task.Run`) when the window first shows it; the picture is redrawn on a worker from a snapshot only when the (body, layer, resource, coverage signature) changed, looked at twice a second (`ScanMapWindow.RefreshSeconds`), and the texture is updated only then. Per frame the canvas draws one texture, about 30 grid lines, one polyline and the markers.

## 3. Numbers (harness `-harness map -site orbit`, `PERIAPSIS_MAP_PHASE=scanmap`, 1600 x 900, `--max-fps 30`)

See the task doc, section Outcome.

## 4. Follow-ups

Hover readout (cell latitude, longitude, height or biome), other projections (the mod has rectangular, Kavrayskiy, polar), the visual layer (no imagery in our data), anomaly markers (S6), a lo-res resource layer that is coarser than the hi-res one (both show the same raster now `[H]`), the scan map in the editor and the hub.
