# Plan 1443: small map, hi-def zoom, palettes and exports of the scan map (S8 of plan 1400)

**Branch:** `1443-scan-maps-polish`. **Task doc:** `1443-scan-maps-polish-task.md`. **Builds on:** 1402 (coverage), 1404 (big map), 1414 (overlays), 1416 (instruments).
**Does not touch:** `sim/Contracts`, module animation state, the overlay on the 3D body.

## 0. Provenance

- Palettes and colour config: the scanner mod's own data files read as text from the modded game, `[P]`: `SCANpalettes.cfg` (types Fixed, Sequential, Qualitative, Diverging; each group has palettes of different colour counts, the count is the "size"; a colour is `r,g,b,a` bytes joined by `|`) and `SCANcolors.cfg` (`defaultMinHeightRange`, `defaultMaxHeightRange`, `defaultPalette`; per body `SCANsat_Altimetry` items with `minHeightRange`, `maxHeightRange`, `clampHeight`, `paletteName`, `paletteSize`, `paletteReverse`, `paletteDiscrete`; per resource `SCANsat_Resources` items with `lowResourceColor` and `highResourceColor` as floats). The files are read at run time from the install's `GameData` (`ScanMapStyles`), nothing is copied into the repo.
- How the mod uses them (the published README and source of `SCANmap`/palette code, read as text 2026-11-02): a palette spreads over the body's height range, optionally reversed and optionally discrete, and the clamp height flattens everything below it. The exact blend rule (even spread of the colours, first colour at the low end) and the clamp meaning (a height below the clamp takes the colour at the clamp) are our reading `[H]`. The "Default" palette name is not in the files: it is our built-in look from plan 1404.
- The hi-def (zoom) map, the small map and the CSV layout are our design `[H]`; the mod has a zoom map window and a small map, and exports its data. Nothing decompiled.

## 1. What was built

- `sim/Scanning/ScanPalettes.cs`: `ScanPaletteLibrary` (parse, `Find(group, size)`, `Sample(colours, t, reverse, discrete)`), `ScanColourConfig` (parse: default range and palette, per-body altimetry setups, per-resource colours), `ScanPaletteChoice`, `ScanMapStyle` (palette resolved against a body's range and clamp; `Altitude`, `Resource`).
- `sim/Scanning/ScanMapDetail.cs`: `ScanMapRegion`, `DrawRegion` (a rectangle of the body sampled afresh per pixel, same rules for which cells show; slope from a padded height grid) and `Csv` (one row per scanned one-degree cell: latitude, longitude, height, slope, biome colour, abundance in percent per resource, empty where that scan did not reveal it).
- `ScanMapRenderer.Draw` takes an optional `ScanMapStyle` (palette for heights, the config's resource colours).
- `godot/Scripts/Ui/ScanMapPicture.cs`: `ScanMapGrounds` (the ground of each body, shared by both maps), `ScanMapStyles` (the mod's files read once on a worker), `ScanMapPicture` (one picture on a worker, uploaded only when what it shows changed).
- `godot/Scripts/Ui/ScanMapWindow.cs`: palette chooser (the built-in one plus the mod's groups), colour count, reverse, banded; the body's palette from the colour config when the body changes; "Hi-def zoom" (the visible part redrawn at its own resolution, up to 1400 pixels across, once the view has rested for one look); Export PNG (the layer over the whole body, 1440 x 720), Export CSV, Open folder.
- `godot/Scripts/Ui/ScanSmallMapWindow.cs`: the small map (key `scansmallmap`), the body under the controlled vessel, four layer buttons, vessel markers, ground track, coverage line; its own rail tool (`ToolRail.ScanSmallMapId`, "Small scan map").
- Exports go to `<game folder>/ScanExport/` (`Boot` sets `ScanMapWindow.ExportFolder`; with no game named, `<saves root>/ScanExport/`). Open folder goes through `ExternalOpen` (recorded, never opened, in a scripted run).

## 2. Performance

The ground of a body is built once on a worker and shared. Every picture (base, hi-def region, export) is made on a worker; the window looks twice a second and uploads a texture only when the (body, layer, resource, coverage, palette, region) key changed. The hi-def picture waits for the view to rest for one look and is not remade while it stays. Per frame nothing is sampled.

## 3. Acceptance

Unit tests (`ScanPalettesTests`, quick tier): palette parsing, sampling (blend, discrete, reverse), colour config, style range and clamp, the palette changes the colours and not which cells show, the region picture shows exactly the scanned cells at its own resolution, the CSV lists only scanned cells. Harness `-harness map -site orbit` with `PERIAPSIS_MAP_PHASE=scanmap` steps 265 to 280: see the task doc.

## 4. Follow-ups

Other projections and the visual layer (no imagery in our data), a hover readout, the mod's per-resource cutoffs and transparency, a bigger or free-form zoom window, the palette choice kept per body between sessions.
