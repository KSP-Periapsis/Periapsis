# Plan 1400: SCANsat as a generic scanning and coverage layer (investigation)

**Branch:** `1400-scansat-investigation`
**Kind:** investigation only. No sim or head code changed.
**Replaces:** item 1 of `backlog/mod-support-queue.md`. **Builds on:** 685/689/692 (orbital survey and abundance overlay, `docs/25` 11.9), 1387 (shape), 1394/1396 (Contract Configurator layer; `SCANsatCoverage()` is `MUnsupported` in `sim/Contracts/Config/Expressions/ExprLibrary.Methods.cs`).
**Task doc:** `1400-scansat-task.md`.

## 0. Provenance and the owner's rules

- Corpus: the modded temp copy (`ksp-nf`), SCANsat 21.1.0.0 (`SCANsat.version`: KSP 1.12.3 to 1.12), installed through CKAN. Read only. Config keys and numbers below are `[C]` (shipped text, `GameData/SCANsat/`).
- Owner rules 2026-11-02: public information allowed, never decompile or open a DLL. **No DLL was opened and no SCANsat source file was read.** Behaviour comes from the project README page https://github.com/S-C-A-N/SCANsat (read 2026-11-02), `[P]` (a README is not a proof). The wiki index (https://github.com/S-C-A-N/SCANsat/wiki: Basic Scans, Advanced Scanning, Stock Resource Scanning, SCANsat Resource Tools/Settings/Scanning, Custom Resource Scanners, Planet Pack Config) could not be loaded by the fetch tool; those pages, and the published source, are where the items marked "SRC" get settled by the plan that builds each piece.
- Grid size, how a cell is marked, save format: not in the shipped text. Marked `[H]` / "SRC".

## 1. Census (denominators)

| Item | Result |
|---|---|
| `GameData/SCANsat` non-asset text files | `.cfg` 92 (Parts 20, Patches 7, Resources 5 + 4 contract files, Localization 8 languages x 7 files, Flags 1); assets: `.mu`, `.dds`, `.png`; 3 DLLs (`SCANsat`, `SCANsat.Unity`, `SCANmechjeb`, not opened); 4 `.scan` asset bundles (UI prefabs, icons, shaders, skin; Unity bundles, not ours to read) |
| Parts | **20** `PART` nodes in 20 `.cfg`: 5 legacy (`SCANsat_Scanner` RADAR, `_Scanner2` SAR, `_Scanner24` MULTI, `_Scanner32` BTDT, `SCANsat_Tracker` MapTraq; `category = none`, `TechRequired = Unresearcheable`, hidden, kept for old craft) and 15 current (`scansat-*`) |
| Modules on the 20 parts | `SCANsat` 20, `SCANexperiment` 17 (all but the 3 BTDT/MapTraq-type parts), `SCANresourceDisplay` 3 (the resource scanners) + patched on, `ModuleKerbNetAccess` 3, `ModulePartVariants` 4, `ModuleCargoPart` 15, `RESOURCE ElectricCharge` inside each `SCANsat` (20) |
| Patches (7 files) | `StockScanners` adds `ModuleSCANresourceScanner` to stock `SurveyScanner` (sensor 128, fov 3, 15 km to 7.5 Mm, best 500 km, 0.5 EC/s) and `OrbitalScanner` (sensor 256, fov 2, 10 to 500 km, best 150 km, 2 EC/s) and `SCANresourceDisplay(Ore)` on `OrbitalScanner`/`SurfaceScanner`; `Tags` adds the `scansat` tag by `:HAS` on the three module names (`:LAST`); `CommunityResourcePack` (11 resources on `SurfaceScanner|OrbitalScanner|scansat-resources*`), `WarpPlugin` (5 more), `Launchpad` (`MetalOre`), `RasterPropMonitor` (ALCOR page, needs RPM), `CommunityCategoryKit` (a filter) |
| Other data | `ScienceDefs.cfg` 5 experiments (`SCANsatAltimetryLoRes`, `...HiRes`, `BiomeAnomaly`, `Resources`, `Visual`; baseValue 10/20/..., results text per body); `SCANcolors.cfg` 3229 lines (per-body altimetry palette `Item` nodes, biome and resource colours); `SCANpalettes.cfg` 1250 lines (Fixed, Sequential, ... palettes); `SCANatm.cfg` 16 lines; `Flags/Agents.cfg` 1 agent; contracts 3 `CONTRACT_TYPE` (Trivial/Significant/Exceptional, see 7) + 1 `CONTRACT_GROUP` |

### 1.1 Sensor bit flags `[C]` (from the `//2^n` comments in the part files)

| bit | value | scan | parts carrying it (of 20) |
|---|---|---|---|
| 0 | 1 | RADAR altimetry (low res) | RADAR, poseidon-3b, seasat = 3 |
| 1 | 2 | SAR altimetry (high res) | SAR, paz, radarsat-2 = 3 (+ tandem-l with 10) |
| 2 | 4 | slope? / biome: `4` appears in MODIS (12), ABI/MSI (140) | 3 |
| 3 | 8 | multispectral (biome+anomaly) | MULTI (24), MODIS (12), ABI, MSI, tandem-l (10) = 5 |
| 4 | 16 | visual low res (MULTI 24 = 8+16; recon 80 = 64+16) | MULTI, kh11, worldview = 3 |
| 5 | 32 | anomaly detail (BTDT) | BTDT, exomars = 2 |
| 6 | 64 | visual high res | ikonos, kh11, worldview = 3 |
| 7 | 128 | resource (stock-style, low) | ABI, MSI (140 = 4+8+128) and the patched `SurveyScanner` = 2 + 1 |
| 8 | 256 | resource (narrow band, detailed) | crism, hyperion, mise = 3 (+ patched `OrbitalScanner`) |

The bit to scan-name mapping is derived from the comments and from the README table (RADAR = RadarLo/Slope, SAR = RadarHi, Multispectral = Biome + Anomaly, BTDT = Anomaly); bits 2, 4 and 7 are not named in the shipped text `[H]`, SRC settles them (the plan that builds the scanner reads the published source for the enum). Values seen: 0 (MapTraq, deprecated), 1, 2, 10, 12, 24, 32, 64, 80, 128 (patch only), 140, 256. **11 distinct on the 20 parts, 12 with the patched stock `SurveyScanner`.** Counts per value: 1 x3, 2 x3, 10 x1, 12 x1, 24 x1, 32 x2, 64 x1, 80 x2, 140 x2, 256 x3, 0 x1 (20).

### 1.2 Scanner part keys `[C]` (20 of 20 `SCANsat` modules; MapTraq is all zero)

| key | values over the 19 live scanners | meaning (`[P]` from the README) |
|---|---|---|
| `fov` | 1, 1.5 (x6), 2, 2.5 (x2), 3 (x3), 3.5, 4 (x4), 5 | half the swath width in degrees at best altitude |
| `min_alt` / `max_alt` / `best_alt` (m) | 0 to 500 000 min; max 2 000 to 1 000 000; best 0 to 750 000 | below min or above max nothing is recorded; below best the fov shrinks linearly; at or above best, the listed fov |
| `requireLight` | True on MULTI, ABI, MODIS, MSI, recon x3, resources x3 (11 parts); False on radar, SAR, BTDT | needs the surface sunlit under the craft |
| `scanName` | RADAR, SAR, Multispectral, Visual, Resource, BTDT | the label in the part window |
| `animationName` | `Deploy` on tandem-l, crism and a few others (3 seen) | deploy before scanning (`ModuleAnimateGeneric`-like) `[H]` |
| `RESOURCE` rate (EC/s) | 0.05 to 4.5 (13 distinct values over 20) | electric draw while scanning |
| `SCANexperiment.experimentType` | `SCANsatAltimetryLoRes` x3, `...HiRes` x4, `BiomeAnomaly` x4, `Visual` x3, `Resources` x3 = 17 | the science a scan completes |
| `ModuleKerbNetAccess` | 3 resource scanners, `DISPLAY_MODES Mode = Resources`, `MinimumFoV 25`, `MaximumFoV 45`, `AnomalyDetection = 0` | stock KerbNet window (see 4) |

Mass 0.02 to 1.75 t, cost 2 500 to 25 000 funds, `entryCost` 10 000 on the legacy ones. A scanner's total swath at best altitude is 2 x fov degrees (README: 5 degrees fov = 10 degree swath = 1/36 of a body per pass).

## 2. The coverage model `[P]`/`[H]`

From the README: each body holds, per scan type, a map of which surface cells have been scanned. Every online scanner on every vessel scans whenever time advances ("no active part is needed"; background scanning can be set per body), including while time-warping: the plugin does not interpolate the path, it samples at a rate set by "Time Warp Resolution" (the README recommends no more than 10 000x). Gaps appear at the poles at low inclination (a ground track never reaches latitudes above the orbit's inclination plus the swath). A pass at altitude h: nothing above `max_alt`; fov = listed at or above `best_alt`, linear below (a 10 degree fov scanner with a 500 km best gives 5 at 250 km); a small body scales the fov up so more of it is covered. Scanned area is the only data shown on the maps. Science: partial at 30 % coverage of a map, rising to 95 %.

`[H]`/SRC (not shipped, not on the README): grid resolution (the maps are 360 x 180 degree cells `[H]`, from memory of the project, not verified); the exact marking rule per pass; how a scan is saved (a `SCANsat` scenario node in the save with a per-body, per-type coverage encoding); the sun test.

Design for us (generic, per the owner): a sim system `ScanCoverage` keyed (body, scan type id) with a lat/long bitmap, fed by a set of `ScannerSpec` (type id, fov, min/max/best altitude, light need, EC rate) that any module can register, queried as `Coverage(body, type)` (percent), `IsScanned(body, type, lat, lon)` and `ScannedAt`. Time warp uses the existing rail propagation to step the ground track at a fixed angular resolution rather than a time step, so 100 000x costs the same as 1x (the SCANsat setting becomes unnecessary). This one system serves SCANsat parts, Contract Configurator's `SCANsatCoverage`, and the stock orbital survey (docs/25 11.9: a `SURVEY` node is a one-bit coverage of a body for a resource; it would become "coverage 100 %").

## 3. The UI SCANsat brings `[P]` (README)

| UI | What | Our home |
|---|---|---|
| Small map | part-window/toolbar; scan indicators and vessel markers | a UiKit window |
| Big map | rectangular, Kavrayskiy VII and polar projections; types Altimetry, Slope, Biome; resizable 560 to 8192 px; export to file; hover readout of coverage and elevation; right click opens the zoom map | `Ui/` window drawing an image from the coverage and the body maps |
| Zoom map | 10x start, 2x min; target selection; MechJeb landing guidance (a separate `SCANmechjeb` DLL, out of scope) | window |
| Hi-Def map | narrow-band resource scanner: 8x to 20x zoom, all resource overlays | window |
| Instruments | location, target distance, altitude, local slope (3 x 3 grid about 5 m), biome, resource, nearest anomaly | a HUD panel |
| Planetary overlay | terrain, biome, resource drawn on the 3D body in map view; replaces the stock resource overlay when on; only scanned areas shown | `OverlayRegistry.Register` row (plan 689) |
| Settings, colour windows | palettes (`SCANpalettes.cfg`), per-body altimetry ranges and clamp, biome and resource colours, export CSV | later |
| Tooltips, Helptips, `scan_*.scan` skin | Unity UI prefabs in asset bundles (not usable: we draw our own) | none |

## 4. What our sim and head already have

| Piece | State |
|---|---|
| Overlay rail (`OverlayRegistry`, `MapView.Survey.cs`, `MapView.Area.cs`, `MapView.Network.cs`) | exists; an overlay is one `Register` call. Abundance overlay draws a 256 x 128 raster on a sphere (plan 685/689/692) |
| Resource abundance field, orbital survey, scanner part data (`ResourceAbundanceField`, `ResourceSurvey`, `OrbitalSurveyRules`, `ResourceScannerData`) | exists; survey is an all-or-nothing flag per (body, resource), completes at once, requires near-polar closed orbit 10 to 500 km |
| `ModuleOrbitalSurveyor` read, `ScanTime`/`SciBonus` unused | exists |
| Biomes (`BiomeLookup`, per-body biome map, `FacilityBiomes`) | exists (biome at a point) |
| Terrain height by position (`PQS`, `docs/14`) | exists; a height raster of a body for the altimetry map needs a sampling pass `[H]` |
| Anomalies | **not in sim** except facility sites (`FacilitySiteSource`); stock monuments need a position source `[H]` (the CC `AnomalySurveyor` pack in plan 1394 needs the same) |
| Contract layer | `SCANsatCoverage` unsupported (8 CC contracts, one group); the SCANsat contract pack (3 types, see 7) is Contract Configurator content, not stock |
| Module registry (plan 1395/1397) | exists: module name to behaviour, part window fields and actions |
| ModuleManager | applies the 7 patches (`:FOR`, `:NEEDS`, `:HAS`, `:LAST`) `[H]` untested here; `@PART[A|B|scansat-resources*]` name lists with a wildcard and `:NEEDS[...]` need F11-level support, check |
| Science (`ModuleScienceExperiment`, `ScienceDefs`) | exists; `SCANexperiment` is a module that completes a named experiment from coverage |
| KerbNet window | not built (docs/25 11.10) |

## 5. Overlap with stock

Stock `ModuleOrbitalSurveyor` (SurveyScanner) and `ModuleResourceScanner` (OrbitalScanner, narrow band) are SCANsat's "stock resource scanning" mode: SCANsat's patch gives those parts its own scanner module too. Our plan-685 survey is the degenerate coverage (full or none). The generic layer replaces the flag with a bitmap and keeps the 685 rules for the stock parts: surveying a body = the stock scanner covering 100 % (its own fov in a polar orbit), no behaviour change visible without SCANsat.

## 6. Ranked follow-ups (each one plan; value = what it unlocks; size S < 1 day, M 1 to 3, L > 3)

| # | Plan | Value | Size |
|---|---|---|---|
| S1 (done, plan 1402) | **Coverage model in sim** (`ScanCoverage` + `ScannerSpec` registry + the swath/altitude/light rule + save node + rail-step ground track), no parts yet; unit tests on fov/altitude/inclination gaps | the base for all; testable alone | M |
| S2 (done, plan 1405: the method, the `SCANsatCoverage` parameter and requirement, `SCANsatLocationCoverage` (a `pqsCity` waits for D), `All`; the 3 SCANsat contracts, KSS BaseScan and BaseRover are playable, the 8 FieldResearch ones still need `CollectScience`) | **`SCANsatCoverage()` hook** in plan 1396's library (answers from S1 for the 8 blocked CC contracts; the `coverage` percent and the `scanType` names AltimetryLoRes, AltimetryHiRes, Biome, ResourceLoRes, ResourceHiRes, VisualHiRes (from the 3 contract files) map to bit sets) | early slice: unblocks 8 of 102 contracts and SCANsat's own 3 types; value only with S3 | S |
| S3 (done, plan 1402; deploy-animation gate and per-body background setting not built) | **`SCANsat` module through the registry** (20 parts' keys, EC draw, light, deploy animation, per-body background rule, part window row "scanning / out of range / no light / no power"), `SCANexperiment` completing an experiment from coverage | the 20 parts work; needs S1 | M |
| S4 | **Big map window** (altimetry from terrain height raster, biome, slope; coverage greying; projections; hover readout). **Built by plan 1404** (equirectangular only; altimetry, slope, biome, resource layers; vessels, ground track, grid, zoom and pan, rail tool and station button). Not built: other projections, hover readout, the visual layer, anomaly markers (S6) | the visible reward ("very fun") | L |
| S5 (done, plan 1414: Overlays-tool rows altimetry, slope, biome, one per resource; a resource layer replaces the stock overlay; a survey shows it everywhere; no legend pill) | **Overlay row** on the 3D map (terrain/biome/resource in scanned area; replaces stock resource overlay when on) and the stock-survey bridge (685 survey = full coverage) | consistency | M |
| S6 (done, plan 1406; the Contract Configurator provider line not wired) | **Anomaly source** (monument positions from the install; detection by scan type): 43 anomalies of 55 placed records, Known/Detailed by bits 16/32, "?"/name markers on the big map | also needed by AnomalySurveyor (plan 1394) | M |
| S7 (done, plan 1416: a rail tool "Scan data" opens a window with place, altitude, terrain, slope 3x3 at 5 m, biome, resources, nearest anomaly, each only where its scan covers the cell; no target-distance row) | **Instruments HUD** (slope 3x3, biome, resource, nearest anomaly) | S | S |
| S8 (done, plan 1443: a rail tool "Small scan map"; the big map's palette chooser reads the mod's `SCANpalettes.cfg` and takes each body's default from `SCANcolors.cfg`, resource colours from it too; hi-def zoom redraws the visible part at its own resolution; Export PNG / Export CSV into `<game>/ScanExport/`) | Small map, zoom/Hi-Def maps, palettes and colour config (read `SCANcolors.cfg`, `SCANpalettes.cfg`), CSV/PNG export | polish | M to L |
| S9 | ModuleManager gaps found by SCANsat's 7 patches (name lists with wildcard, `:NEEDS`) | if the patcher fails | S |
| later | MechJeb landing guidance, RasterPropMonitor pages, planet-pack colour configs | none worth now | - |

Recommended order: **S1, S2, S3 (together make the parts and the 8 contracts work), S4, S5, S6, S7, S8.**

## 7. Contract Configurator coverage hook (early slice, S2)

Three SCANsat contracts (`SCAN_Trivial`, `SCAN_Significant`, `SCAN_Exceptional`, all `group = ScanSatOfficial`, topic Science) use `SCANsatCoverage` as PARAMETER (type `SCANsatCoverage`, keys `targetBody`, `coverage` 75/85/95 percent, `scanType`) and as REQUIREMENT (`minCoverage`, `maxCoverage` 70/..., `scanType`); `scanType` is one of the six names `AltimetryLoRes`, `Biome`, `AltimetryHiRes`, `ResourceLoRes`, `ResourceHiRes`, `VisualHiRes`; a `PartUnlocked` requirement names the part for that type. Rewards: 40 to 60 k (trivial), 50 to 70 k (significant), 60 to 80 k (exceptional) funds, reputation 1 for trivial. So the hook has two shapes: the CC expression `SCANsatCoverage(...)` on a body (plan 1396) and a `SCANsatCoverage` parameter/requirement type (plan 1394's later slice "G"). Both read `ScanCoverage.Percent(body, typeSet)`.

## 8. Open questions (SRC)

**Settled by plan 1402** (published source, `[P]`): grid 360 x 180 one-degree cells, the marking box, the bit mapping (bit 2 = VisualLoRes, bit 4 = Anomaly, bit 7 = ResourceLoRes; the table in 1.1 guessed otherwise), the warp bisection, the save encoding. See `1402-scan-coverage.md` section 1. What stays open below is S4 and later.

Grid resolution and marking rule; the exact bit-to-scan mapping for bits 2, 4, 7; the save format (we may keep our own, as we did for `SURVEY`); what "Time Warp Resolution" does; how the narrow-band hi-def mode ties to the resource coverage; the altimetry/slope derivation. All answerable from the published source and wiki pages above, not from the DLL.
