# Task 1443: small map, hi-def zoom, palettes and exports of the scan map

Done:
1. Branch `1443-scan-maps-polish` from `origin/main`.
2. Read the mod's `SCANpalettes.cfg` and `SCANcolors.cfg` as text (`1443-scan-maps-polish.md` section 0).
3. `sim/Scanning/ScanPalettes.cs`, `ScanMapDetail.cs`, the style parameter of `ScanMapRenderer.Draw`.
4. `godot/Scripts/Ui/ScanMapPicture.cs` (shared ground, styles, picture), `ScanMapWindow.cs` (palette, hi-def zoom, exports), `ScanSmallMapWindow.cs`; rail tool `Small scan map` (`ToolRail.ScanSmallMapId`, `ToolIcons.ScanSmallMap`, `Hud.ScanSmallMap`); `Boot` sets the export folder.
5. Tests: `tests/Periapsis.Sim.Tests/ScanPalettesTests.cs` (7, quick tier). Harness: `MapCheck.ScanMap.cs` steps 265 to 280 (`-harness map -site orbit`, `PERIAPSIS_MAP_PHASE=scanmap`).
6. `docs/plans/1400-scansat.md` S8 row updated.

## Outcome

Harness `-harness map -site orbit`, `PERIAPSIS_MAP_PHASE=scanmap`, `PERIAPSIS_SCAN_POLISH_ONLY=1` (skips plans 1404/1414/1416's steps, which a full run through the refactored window also passed with no failure up to step 264), 1600 x 900, `--max-fps 30`, `--audio-driver Dummy`, temporary saves and settings, Kerbin, polar orbit 200 km, 8 orbits of three fixture scanners; the install is a modded game (40 palette groups, 17 bodies in the colour config).

| Check | Result |
|---|---|
| Small map from the rail | open on the home body, 1 picture, coverage text "Alt 71.7 % scanned", 1 marker; sampled texels (4080) that disagree with `ScanIsScanned`: altimetry 0, biome 0 |
| Hi-def zoom (zoom 6 on the vessel) | one region picture 1132 x 614 over 120..180 E, -15.4..17.2 N (the base picture is 720 x 360 for the whole body), 1.2 s on a worker; sampled pixels (11 088) that disagree with the session's coverage: 0; remade with the view unchanged for 2 s: 0 |
| Palette change (RdGy, 11 colours, reversed) | the picture changes, sampled texels still agree with the coverage (0 of 4080 wrong) |
| Export PNG | 1440 x 720, 10 095 lit samples, written to `<saves>/ScanExport/Kerbin-altimetry-<time>.png` |
| Export CSV | header `latitude,longitude,altitude_m,slope_deg,biome,Ore_percent`, 51 105 rows = the cells of the largest single map (union of the five scans is at least that) |
| Open folder | recorded by `ExternalOpen` (1), never opened |

Shots (in the scratchpad `run2/out`): `scansmall.png`, `scanzoom.png`, `scanpalette.png`, `scanexport.png` (the exported file).
