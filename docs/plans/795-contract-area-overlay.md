# Plan 795: Contract area overlay in the tracking station and map

**Closes:** backlog stub `contract-area-overlay` (owner, 2026-10-31; deleted).

## Problem

A field-research contract asks for a place: a body, a biome and a situation ("splashed down in the deserts"). Where that
place is small (water inside a desert, plan 792: 29 of 98,737 points on the 0.1 degree grid) nothing on the map says where.
The owner also asked for a "View in tracking station" button on such a contract, in Mission Control and in the contracts
list, opening the station on the body with the area drawn.

## Change

- `sim/Contracts/ContractArea.cs`: `ContractArea(Body, Biome, Situation)` and `ContractArea.Of(contract)`, the first
  unfinished research line that names a biome. Situation from the line's words (`ResearchSituationWords`): splashed,
  landed, else the whole biome.
- `sim/Presentation/ContractAreaMap.cs`: a 2048 x 1024 raster (0.18 degrees, the ore overlay's layout: row 0 south,
  u = elevation longitude / 2 pi) of the cells in the biome that satisfy the situation by our own terrain
  (`BodyElevationSampler`: splashed below 0 m, landed at or above). `CellCount` is the exact count; `ToRgba` grows each cell by
  2 texels for drawing only, so a lake of 17 texels is a patch the eye finds. Colour magenta (the ore ramp is blue to red),
  alpha as the ore overlay's.
- `DemoFreePlaySession.ContractArea.cs`: `ContractAreaOf(contractId)` and `ContractAreaMapTask(area)`: the raster is made
  once per place on a worker thread (`Task.Run`, parallel rows) and kept for the session; the head polls `IsCompleted`.
- `godot/Scripts/Map/MapView.Area.cs`: one overlay sphere (shell 1.008, above the ore's 1.004) on the body of the
  highlighted contract's place, drawn with the ore overlay's stripe shader (`StripedMaterialFor`); a texture is made once per
  raster. One `OverlayRegistry.Register` row, "Contract area" under "Contracts", listed while a contract with a place is
  highlighted, detail line "Splashed down in Deserts: 17 cells" (or "working it out" while the worker runs).
- `MissionControlModel.HasWaypoints` counts a contract with a place, so the existing "View in tracking station" button
  (Mission Control, and the hub's contracts list) is shown for it and stays hidden for a research line without a biome.
  `TrackingStationController.ViewContract` falls through orbit and waypoints to the area: highlights the contract,
  `MapView.ViewContractArea` switches the overlay on and focuses the body.

## Outcome

Quick tier: 1090 Data and 4960 Sim tests pass. `ContractAreaTests`: place from a research line (splashed, landed, whole
biome), none without a biome or when finished, the button rule, the words, and (install tier) on the home body's deserts
at 1024 x 512 splashed + landed = whole biome, unknown biome gives no raster, every counted cell is drawn.

Harness `-harness mission-control` (new `MissionControlCheck.Area.cs`), home body, deserts, splashed, 2048 x 1024:

| Number | Value |
|---|---:|
| splashed cells | 17 |
| landed cells | 31,918 |
| whole biome | 31,935 (17 + 31,918) |
| overlay's cells after View in tracking station | 17 (an independent build: 17) |
| View in tracking station on the same contract without a biome | hidden |
| camera sun overhead (dot of the point and the light) | 0.9997 |
| pixels of the map picture that differ with the overlay on and off | 175,249 |

The row switches the overlay off and on (mesh visible false/true); leaving the station clears the highlight.
`-harness tracking` (low quality) passes. Screenshot `mc-station-area-1600x900.png` at normal quality.

The scenario's earlier check "a completed contract must leave the tracker" fails on `origin/main` as well (it runs before
the area steps and touches none of this code).
