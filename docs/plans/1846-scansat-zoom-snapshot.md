# 1846: the SCANsat zoom map in a flight: a snapshot, not a host fault

**Branch:** `1846-scansat-database` (from `1843-scansat-list-zoom`, commit `50490d3d`). **Builds on:** 1843 (the zoom toggle, the zoom picture at 60 s).

## Problem

1843 left the zoom map open question: "grey with a dark rectangle at 60 s; the log says `scanning unknown`; height maps finish early". 1843 said the rectangle sat in a region the build had not filled. This plan asked whether the host or its stand-ins cause it.

## Finding: no host fault. The zoom map is a snapshot of the coverage at its last pass

**Reference source.** The installed SCANsat is release tag `21.1` (info version `2b660e6d`). The source checked out for 1843 was `22.1` and names differ (`dataStep` and `dataStart` exist only in 21.1; `buildStep` and `passComplete` only in 22.1). All source citations below are 21.1 (`SCANsat/SCANcontroller.cs`, `SCAN_Map/SCANmap.cs`, `SCAN_Unity/SCAN_UI_ZoomMap.cs`).

**(a) Scanning starts through the module.** `SCANsat.startScan` (part module) calls `registerScanner`: `scanning = true`, then `SCANcontroller.registerSensor(vessel, ...)`. `SCANcontroller.addVessel` re-registers a vessel's scanning modules on vessel create or dock (`newVesselCheck`, `dockingEventCheck`, after 45 frames). The probe shows the module `scanning=True`, `scanningNow=True`, and the vessel `isVesselKnown: True` at every probe from 10 s to 60 s. `scanning unknown` appears in none of the four probe runs; the 60 s line reads `scanning True`. The earlier "unknown" was not reproduced.

**(b) The map fill.** `SCAN_UI_ZoomMap.Update` calls `spotmap.getPartialMap(...)` only while `!isMapComplete()`. `getPartialMap` fills one row per call, and writes `palette.Clear` only for NaN coordinates. A pass starts in `resetMap`, which runs when the window opens, moves, or changes its colour, type or resource (`RefreshMap` is the call the colour and type controls make). Nothing else rebuilds the map: `MapRefresh` (`zoomMapRefresh`) is an unused setting in 21.1, and no code path re-runs the pass when new coverage arrives. Vessel lock centres the map only on open and on user actions. So the zoom map is a snapshot of the coverage at the moment its pass ran.

**(c) The height map is not a dependency of the zoom pass.** `SCANcontroller.checkHeightMapStatus` builds the height map 120 columns per frame (`generateHeightMap(ref dataStep, ref dataStart, 120)`). The zoom pass takes elevation from `SCANUtil.getElevation` (the body's terrain system) for covered cells, so it does not wait for the height map. The height map finished at about 50 s; the zoom pass finished at 25 s. "Finishes early" is not a fault.

**(d) The dark rectangle is correct data.** Measured on the zoom map's texture at 60 s (`SCANmap.map`, 360 by 240):

- 83,100 pixels are unscanned: grey (0.50, 0.50, 0.50) at alpha 0.40.
- 3,299 pixels are scanned: near-black (0.02 to 0.03 grey), opaque.
- The probed elevation under the craft is -1,126.8 m at 10 s, -1,117.6 m at 30 s, -1,070.6 m at 60 s. That is the deep end of the colour scale (the legend runs -1,200 to 4,900), so the scanned swath is drawn black.

**(e) The swath is the track, and the snapshot is old.** Altimetry coverage on the equator, from the probe (lon runs, the first run's lat-0 cells):

| t (s) | coverage at lat 0 | zoom pixels (scanned) |
|---|---|---|
| 10 | 164..167 (4 cells) | not built |
| 20 | 164..169 (6) | pass running (198/240 rows) |
| 25 | 164..170 (7) | pass done (240/240) |
| 30 to 40 | 164..170 to 164..172 | 3,299 (frozen) |
| 50 | 164..174 (11) | 3,299 (frozen) |
| 60 | 164..175 (12) | 3,299 (frozen) |

The pass made at 15 to 25 s held the coverage of that time. The picture at 60 s showed that snapshot: it was not the current coverage.

## Change

Only the harness changes. Nothing in the host or the stand-ins changed, because none is at fault.

| File | Change | Why |
|---|---|---|
| `godot/Scripts/Harness/Flight/ScansatFlightCheck.cs` | A reflection probe every 5 s from 10 s to 70 s (`Probe`): `dataStep`, `dataStart`, `currentlyBuilding`, `buildingData` (body, built, controller and map flags), `heightMapRequests` (absent in 21.1), the active sensor and vessel counts, the registry (`knownVessels`, each vessel's sensors), `isVesselKnown` for each vessel, the scanning module's `scanning` and `scanningNow`, the big and zoom maps' `mapstep`, `mapheight` and the texture's pixel histogram, the craft's elevation (`SCANUtil.getElevation`), and the altimetry coverage runs on the equator. | Task step 1: the existing dump showed only "=set". |
| same | `RefreshZoomMap` at 40 s: the zoom map's own `RefreshMap` (the call a colour change makes), once. | The picture at 60 s then shows the current coverage. Measured below. |
| `modhost/Runtime/NativeModuleProvider.cs` | `ComponentObjects(typeName)`: the scene's components of one type, as objects, for the probe. Reads only. | The probe needs the component objects; `DescribeComponents` returns text. |

## Verification

Harness `scansat-flight` (`PERIAPSIS_MODHOST_NATIVE=1`, `-install` a mod-test copy of the reference install, the 51-mod `-mods` list, `-site orbit -orbit-alt 100000`, a scanner craft with `scansat-radar-poseidon-3b-1`, `--max-fps 30`, `--audio-driver Dummy`, fresh `-saves`, `-content-settings` and TEMP under `C:\tmp\p1846b-*`). Each run exits 0.

| Run | Folder | Refresh | Zoom picture at 60 s: scanned pixels | Coverage at 60 s (lat 0) |
|---|---|---|---|---|
| 1 (probe, no pixels) | `p1846b-out1` | no | not counted | 12 cells |
| 2 (pixel count) | `p1846b-out2` | no | 3,299 | 12 cells |
| 3 (histogram) | `p1846b-out3` | no | 3,299 (83,100 unscanned, 3,299 near-black) | 12 cells |
| 4 (coverage runs) | `p1846b-out4` | no | 3,299, frozen from 25 s | 164..175 |
| 5 (refresh at 40 s) | `p1846b-out5` | `RefreshMap` at 40 s | **6,555** (pass 40 to 55 s; 0 red redline at 60 s) | 164..175 |

- Before (run 4): the zoom pixel count is 3,299 at 30, 40, 45, 50 and 60 s, the same snapshot from the pass at 25 s.
- After (run 5): the refresh raised the pass (mapstep 98 at 45 s, 198 at 50 s, 240 at 55 s); the count is 6,555 from 55 s on, matching the coverage that the probe reports at that time. `scansat-flight-zoom.png` (run 5) shows the swath spanning the track; before (run 4) it showed the shorter swath.
- `scanning True` at every probe (10 to 60 s); `scanning unknown` in none of the five logs.
- `harness-scansat-flight.json` and the map and engineer pictures are in each run folder.

Quick tier and build warnings: see the hand-back.

## What this does not settle

- Whether the real game's zoom map refreshes itself as coverage grows. The 21.1 source has no such path; a player sees the same snapshot until a colour, type or resource change, a move, or a reopen. If the owner wants the zoom to follow coverage live, that is a feature (a periodic `RefreshMap` on coverage change), not a host fault; it belongs in `docs/plans/backlog/`.
- The mapping from the picture's x-axis to longitude. The zoom map centre stays on the position of its last reset (10 s here), so the swath's pixel position is not read as a longitude; only the pixel counts and the coverage runs are compared.
- Plan 1843's open question (what gave the home body's neighbour data in plan 1684) is unchanged.
