# Task 1404: the big scan map window

Done:
1. Branch `1404-scan-big-map` from `origin/main`.
2. Read the mod's published map source for the look (`1404-scan-big-map.md` section 0).
3. `sim/Scanning/ScanBigMap.cs`, `ScanCoverage.Clone`, `DemoFreePlaySession.ScanMap.cs`.
4. `godot/Scripts/Ui/ScanMapWindow.cs`; rail tool `Scan map` (`ToolRail.ScanMapId`, `ToolIcons.ScanMap`), `Hud.ScanMap`, tracking station button (`TrackingStationView.BindScanMap`).
5. Tests: `tests/Periapsis.Sim.Tests/ScanBigMapTests.cs` (6, quick tier). Harness: `MapCheck.ScanMap.cs`, `-harness map -site orbit` with `PERIAPSIS_MAP_PHASE=scanmap`.
6. `docs/plans/1400-scansat.md` S4 row updated.

## Outcome (harness, Kerbin, polar orbit 200 km, 8 orbits of three fixture scanners through the real `ScanPass`, 1600 x 900, `--max-fps 30`)

| Check | Result |
|---|---|
| Coverage shown vs `ScanPercent` | text starts "Altimetry 71.7 %" = the session's mean of lo 78.9 and hi 64.5; biome 64.5, resource lo 69.8 / hi 64.5 |
| Sampled pixels that disagree with `ScanIsScanned` (4080 per layer) | altimetry 0, slope 0, biome 0, resource 0 |
| Ground of Kerbin (720 x 360 height, slope, biome, Ore) | 650 to 820 ms once, on a worker thread |
| Picture of a layer | 11 to 13 ms on a worker thread |
| Rebuilds with the coverage unchanged for 2.5 s | 0 |
| Rebuilds after one more orbit of coverage | 1 |
| Frame rate with the window open (capped at 30) | 30.0 |
| Vessel markers, ground track points | 1, 241 |
