# Plan 1402: scan coverage model and the SCANsat parts (S1 and S3 of plan 1400)

**Branch:** `1402-scan-coverage`
**Task doc:** `1402-scan-coverage-task.md`. **Builds on:** 1400 (investigation), 1395/1397/1398 (module-behaviour registry), 685 (survey).
**Does not touch:** `sim/Contracts` (plan 1399), `data/Model` (plan 1401). S2 (the `SCANsatCoverage()` hook) is a few lines later on the query API below.

## 0. Provenance

- Part keys and numbers: `[C]`, the shipped SCANsat 21.1 text in the modded copy (read only).
- Behaviour: `[P]`, the mod's **published source, read as text** (GitHub), never a binary, 2026-11-02. Files: `SCAN_Data/SCANtype.cs` (https://raw.githubusercontent.com/S-C-A-N/SCANsat/dev/SCANsat/SCAN_Data/SCANtype.cs),
  `SCANcontroller.cs` (https://raw.githubusercontent.com/S-C-A-N/SCANsat/dev/SCANsat/SCANcontroller.cs and the `master` copy), `SCAN_Data/SCANdata.cs`, `SCANutil.cs`, `SCANsat.cs` (master),
  `SCAN_PartModules/SCANexperiment.cs` (dev). The `master` branch of the repository is an older layout; `dev` is current. Our code is written from the described rules, not copied.

## 1. The 1400 `[H]`/SRC items, resolved

| Item | Answer (`[P]`) | Where used |
|---|---|---|
| Grid | one-degree cells, 360 x 180 per body per scan bit; index `floor(lon + 180)`, `floor(lat + 90)` | `ScanCoverage` |
| Bit mapping | 1 AltimetryLoRes, 2 AltimetryHiRes, 4 VisualLoRes, 8 Biome, 16 Anomaly, 32 AnomalyDetail, 64 VisualHiRes, 128 ResourceLoRes, 256 ResourceHiRes (so 1400's guess "bit 2 = slope, bit 4 = visual lo, bit 7 = stock resource" is corrected: bit 2 (value 4) is VisualLoRes, bit 4 (16) is Anomaly, bit 7 (128) is ResourceLoRes). A part's `sensorType` is a set of these. | `ScanTypes` |
| Marking rule | box of cells around the cell under the craft: latitude from -f to +f1 (f whole degrees of the fov, f1 = f + the fraction rounded), longitude the fov over cos(latitude of the row) the same way, held to 120; fov held to 20; a box past a pole folds back and shifts longitude by 180 | `ScanPass.Mark` |
| Altitude | nothing below `min_alt` (floor held 100 km under the SOI) or above `min(max_alt, SOI)`; fov linear below `best_alt` (capped at SOI) | `ScannerSpec.Refusal/FovAt` |
| Small body | fov times sqrt(600 km / radius), floored at 1 | `ScanPass.EffectiveFov` |
| Light | sensor with `requireLight` is skipped when the vessel is in darkness (the body's sun test at the sample time) | `ScanSample.Sunlit` |
| Background | every vessel scans, loaded or not; a setting limits it per body (not built: always on) | `StepScanning` |
| Time warp | the mod bisects the interval since the last scan up to a "time warp resolution" (default 20) and stops early when two samples are within 1 degree. **Ours:** bisect until the ground points are within 0.5 degree and the interval is at most 1/16 orbit (aliasing guard), so no setting | `ScanPass.Run` |
| Save | per-body node with the `Int32[360,180]` bit grid, serialised, compressed, base64. **Ours:** one `SCANCOVERAGE` node per (body, bit) under the resource scenario with `body`, `type`, `cells` (deflate of the bits, base64) `[H]` | `ScanCoverageStore.WriteTo/ReadFrom` |
| Percent | mean over the bits of covered cells / 64800, the mod caps at 99.9 below full (not kept) | `ScanCoverageStore.Percent` |
| Science | `SCANexperiment` experiment ids map to bits (LoRes 1, HiRes 2, BiomeAnomaly -> Biome 8, Resources -> 256, Visual -> 64); coverage above 97.5 counts as 100, below 30 as 0; data = fraction x cap x data scale | `ScanExperimentModuleDefinition` |

Not resolved: the exact meaning of the contract `scanType` names beyond the nine bits (`SCANsatCoverage` is S2; the six names `AltimetryLoRes`, `Biome`, `AltimetryHiRes`, `ResourceLoRes`, `ResourceHiRes`, `VisualHiRes` map one-to-one to the enum names and are in `ScanTypes.Parse`); the deploy animation some parts name (`animationName`) is not required to scan `[H]`.

## 2. What was built

- `data/Parts/Modules/ScannerModules.cs`: `ScannerSpec` (type bits, fov, min/max/best altitude, light, name, EC rate, with the gate and fov rules), `ScannerModuleDefinition` (a module definition that also says what it senses), `ScannerSpecs.Of(part)`. **Any mod's scanner module registers with `ModuleBehaviourRegistry.Register(new MyDef())`**; the session finds it through the same rule.
- `data/Parts/Modules/ScanSatModules.cs`: `ScanTypes`, `SCANsat` (scanner: keys, EC draw, Start/Stop action, part-window readout: status Scanning / Stopped / No power / Too low / Too high / No light, altitude band, swath, coverage of the body) and `SCANexperiment` (readout, "Collect scan data" action). Both registered in the built-in set.
- `sim/Scanning/`: `ScanCoverage` (one bitmap), `ScanCoverageStore` (per body and bit; `Percent`, `IsScanned`, save), `ScanPass` (mark and the angular ground-track walk).
- `sim/Presentation/DemoFreePlaySession.Scan.cs`: `StepScanning` (every step, once per game second of time at least), scanners of every vessel (stopped or unpowered ones left out), the primary and unloaded vessels alike from their state at now (Kepler back to the last scan), `SaveScanCoverage` before a save, `CollectScanScience`.
- Query API for S2 and the map windows: `session.ScanPercent(body, bits)` / `ScanPercent(body, "AltimetryLoRes")`, `ScanIsScanned(body, bits, lat, lon)`, `ScanMaps` (the store).

Limits `[H]`, stated where they matter: a landed vessel scans nothing; altitude is above sea level (the mod's first sample uses radar altitude); the sun test is the sunward side of the body; the vessel's path between two scans is its Kepler orbit from its state now, so a burn inside one scan interval is approximated; `SCANexperiment` data goes into the part's store (`Review data` is on the science dialog of a container; a part with no container module has no review row yet).

## 3. Numbers (fast tests, no install)

Analytic polar orbit over a body of radius 600 km, rotation 21 600 s, fov 5, best altitude 100 km:

| Check | Result |
|---|---|
| Equator row after 5 orbits | 132 cells; analytic 10 crossings x (11 + 1.09 drift + 1) = 131 |
| Warp invariance, pure | 5 orbits in 1 s steps 55.887 %, 600 s steps 55.840 %, one jump 55.841 % |
| 12 orbits in one jump vs 30 s steps | 73.51 % vs 73.50 % |
| Above max altitude / below min | 0.000 % |
| Light scanner: never lit / half lit / always lit | 0 % / 28.7 % / 55.9 % |
| Half the best altitude | 72 cells against 65 analytic and 130 at full altitude |
| Equatorial orbit | poles (80 degrees) unscanned; the equator row full; 11 rows covered |
| Small body | fov x sqrt(3) on a 200 km body, held to 20 |
| Flown synthetic part, 2 orbits at 200 km | 1x 28.114 %, 100x 28.085 %, 1000x 28.049 % |
| EC draw | 20 s at 2 EC/s = 40.00 drawn; stopped scanner draws 0 and scans nothing |
| Save | `SCANCOVERAGE` round trips (percent equal to 1e-6) |

Modded copy (install tier): 20 parts with a `SCANsat` module, 19 with a scanner (MapTraq senses nothing), 17 with `SCANexperiment`, both modules leave the unsupported report; seasat radar draws 30.00 EC over 30 s (config 1 EC/s), covers 29.56 % of Kerbin in 3 polar orbits at 150 km with a 60-cell equator row, covers nothing at 700 km ("Too high"); a scan experiment gives 20 data (cap 10 x data scale 2) above 97.5 % and refuses below 30 %.

## 4. Follow-ups

S2 (`SCANsatCoverage()` in plan 1396's library and the parameter/requirement type): read `ScanPercent`. S4 big map: read `ScanMaps.Map(body, bit)` cells. S6 anomaly source: needs positions; the Anomaly bit is already covered. A scan setting "background scanning per body" and the deploy animation gate are not built.
