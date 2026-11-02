# Plan 1416: SCANsat instruments panel (S7 of plan 1400)

**Branch:** `1416-scansat-instruments`. **Builds on:** 1402 (coverage), 1404 (big map, `ScanMapSourcesFor`), 1406 (anomalies), 1414 (overlays). **Task doc:** `1416-scan-instruments-task.md`.

## Goal

A small movable window opened by a tool in the rail (not a standalone button) that reads out what the scans of the body have revealed about the ground under the controlled vessel, the counterpart of the SCANsat mod's instruments panel.

## Provenance

README of github.com/S-C-A-N/SCANsat (read 2026-11-02) lists the instruments: location, altitude, local slope (a 3 x 3 grid about 5 m), biome, resource, nearest anomaly `[P]`. Which scan gates which row is our choice `[H]`: terrain height needs either altimetry scan, slope the high-resolution one, biome the biome scan, resources either resource scan, anomalies the anomaly scan (name only with the detail scan, as the big map). Nothing decompiled. Designed generically: it reads `ScanCoverageStore`, `AnomalyCatalogue` and the body sources, not part names.

## Design

- `sim/Scanning/ScanInstruments.cs`: `ScanInstrumentReadout`, `ScanInstrumentAnomaly`, and pure `ScanInstrumentMath` (`SlopeDegrees`: nine heights 5 m apart combined by Horn's weights, longitude step scaled by cos latitude; `DistanceAndBearing`: haversine and initial bearing; `NearestAnomaly`).
- `DemoFreePlaySession.ScanInstrumentsOf(vesselIndex = primary)`: place, altitude, then each row only where its scan covers the cell under the vessel.
- `godot/Scripts/Ui/ScanInstrumentsPanel.cs`: `DraggablePanel` (key `scaninstruments`), reads four times a second while shown, writes a label only when its text changed. Rail tool `scaninstruments` (`ToolRail`, `ToolIcons.ScanInstruments`), wired in `Hud`.
- Not built: target distance row (the Docking tool has it), landing guidance (MechJeb, out of scope).

## Acceptance

Unit tests of the arithmetic (flat, ramps north and east at 60 degrees latitude, missing height, bearing, nearest/detail). Harness `map` phase `scanmap` steps 263 to 264: the rail tool opens the window, each row is shown exactly where its scan covers the cell, `scaninstruments.png`. Quick tier green, godot 0 warnings.

## Outcome

See the task doc.
