# Task 1414: the scanned ground on the 3D map

Done: `sim/Scanning/ScanBigMap.cs`, `godot/Scripts/Map/MapView.ScanOverlay.cs` (+ two lines in `MapView.cs`), `tests/Periapsis.Sim.Tests/ScanBigMapTests.cs` (3 new), harness in `MapCheck.ScanMap.cs` (steps 258 to 263 after the big map's).

## Outcome (harness `-harness map -site orbit`, `PERIAPSIS_MAP_PHASE=scanmap`, Kerbin, fixture scanners through the real `ScanPass`, 1600 x 900, `--max-fps 30`)

| Check | Result |
|---|---|
| Rows listed in the Overlays tool | scan:altimetry, slope, biome, resource:Ore |
| Sampled texels that disagree with `ScanIsScanned` (4080 per layer) | altimetry 0 (3213 shown), resource 0 (2841 shown) |
| Resource layer on | stock abundance overlay off; off again: stock overlay back |
| Redraws with the coverage unchanged for 2 s | 0 |
| Shots | `scanoverlay.png`, `scanoverlay-resource.png` (camera on the sun's side, so the lit side is shown) |
