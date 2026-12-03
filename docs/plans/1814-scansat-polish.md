# 1814-scansat-polish.md — SCANsat's map polish: label, dark patch, height-map pace

**Branch:** `1814-scansat-polish` (from `1811-scansat-map`). **Builds on:** 1811 (the big and zoom maps open), 1798 (the terrain stand-in).

## Goal

Three things seen in the 1811 pictures, each measured before any change:

1. The map label reads "Map Database Generating 0.1%" for the whole build, which ends at about 50 s.
2. The zoom map has a dark rectangle at its centre.
3. The height map builds at about 3 rows a second, 360 `GetSurfaceHeight` calls a row.

## Findings

**(3) Terrain query cost: measured, not the bottleneck.** `Terrain_height_query_cost_is_measured` (install tier) times the same 360-point grid through three layers, 20 rows each:

| Layer | Mean per call |
|---|---|
| Our hook (`GameHooks.TerrainHeight`, the session's sampler) | 1.44 us |
| Stand-in `PQS.GetSurfaceHeight` (adds the vector to lat/lon) | 1.8 to 3.6 us (run to run) |
| `SCANUtil.getElevation` (SCANsat's helper) | 1.8 to 1.9 us |

In the real build (`-harness scansat-flight`, temporary counters on `PQS.GetSurfaceHeight`, removed again): 73,199 calls in total, 14,281 of them by 6 s and 73,199 by 50 s, and **129.7 ms of wall time spent inside the stand-in over the whole build**. That is about 1.8 us a call in the real run (129.7 ms over 73,199 calls) and about 0.3 % of the 44 s of build. The query does not pace the build: 360 calls a row is about 0.7 ms a row, and the build runs at about 4 rows a second of sim time. The pace comes from SCANsat's own scheduling, which this plan did not find. No change was made to the query: it already does no allocation (the hook and the stand-in read values, with no boxing or per-call objects), and a cache keyed by lat/lon would change heights, which `Scansat_reads_our_terrain_heights` (under 1 m against SCANsat's own helper) does not allow to be approximated.

**(2) Dark rectangle: located in the texture's own pixels, cause not found.** `ScansatFlightCheck` now logs each texture's bounds of opaque near-black pixels. The zoom map's picture (360x240) has one solid, opaque, near-black rectangle, pixels (141,90) to (215,133), 75 by 44, 3,299 pixels of 3,300 (centre pixel rgba 6,6,6,255). The big map picture has only 60 such pixels at its edge (688,176 to 697,181), so the patch is specific to the zoom map. The head draws the texture as it is; the picture holds the patch. SCANsat's spot map (`SCANmap`, `getPartialMap`, `centerAround`) writes the pixels; its source is not in the install's files and the public source read here did not show the fill. Not fixed.

**(1) Label: not found in this build.** Across the whole build, the harness's GUI model and the scene's text components (`FindTexts`, every component with a string `text`) hold no text containing "Database", "Generat" or "%" except SCANsat's legend labels ("10%", "100%", inactive). The text "Map Database Generating" appears in no file of the install, in the DLLs (UTF-16 search of `SCANsat.dll` and `SCANsat.Unity.dll`), or in the repository. It may come from an LZMA-compressed bundle (`scan_prefabs.scan`), which this plan did not decode. Without the label in the scene, there is no generic fix to make. Not fixed; the owner's screenshot of the label would tell which object it is.

## Changes

| File | Change |
|---|---|
| `godot/Scripts/Harness/Flight/ScansatFlightCheck.cs` | Logs build labels (every frame until the map shot, on change), each SCAN texture's size, alpha and bounds of its dark pixels, and the scene's `Database`/`Generat` texts at each probe. |
| `modhost/Runtime/NativeModuleProvider.cs` | `FindTexts(contains)`: a diagnostic that lists scene components with a string `text`. Reads only. |
| `modhost/Tests/ScansatFlightTests.cs` | `Terrain_height_query_cost_is_measured`: prints the per-call cost of the three layers. |
| `docs/plans/1814-scansat-polish.md` | This plan. |

## Verification

- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors. `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: Data 1330 of 1330, ModHost.Native 122 of 122, Sim 6188 of 6189 (1 skipped, install tier).
- Install tier `ScansatFlightTests` on the install copy: all 6 pass, including the toolbar test (big and zoom maps open, no caught SCANsat line) and the new cost test.
- Harness `scansat-flight`: map picture and engineer picture taken; the big map and zoom map open; the height map finishes at about 50 s ("All Height Maps Generated" logged).

## Open

1. The label: find its object (a screenshot with the label, or the bundle's text objects).
2. The dark rectangle: the cause is in SCANsat's spot map; the next step is to read the spot-map fill in the mod's own code (its public source) and compare with the 75 by 44 rectangle's grid.
3. The build's pace (about 4 rows a second of sim time): SCANsat's own scheduling of `getPartialMap`, not the query.
