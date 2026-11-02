# Plan 1406: anomaly positions and scan reveal (S6 of plan 1400)

**Branch:** `1406-anomaly-positions`. **Task doc:** `1406-anomaly-positions-task.md`. **Builds on:** 1402 (coverage model), 1404 (big map), docs/17 section 13 (placed surface objects, plan 346).

## 1. Source of the data

The install already holds the anomalies as placed surface objects of `sharedassets9.assets` (docs/17 section 13, `SurfaceObjectCatalogue`, `[C]`): 55 records on 15 bodies. Nothing new is read from the bytes. We already draw them as surface scenery (`SurfaceObjectNodes`) through `SurfaceObjectFrames`, so the anomaly positions are the same numbers the scenery stands at.

An anomaly is a record that is not a facility: `KSC`, `KSC2`, `IslandAirfield`, `MobileLaunchPad`, `*_Launch_Site`, `CommNetDish*` are left out `[H]`. SCANsat builds its list from every `PQSCity` of a body and its published source does not say what it skips (https://raw.githubusercontent.com/S-C-A-N/SCANsat/master/SCANsat/SCAN_Data/SCANdata.cs, read as text 2026-11-02, `[P]`).

## 2. Numbers

55 placed records, 12 facilities/launch sites/dishes left out, **43 anomalies**: Kerbin 8, Mun 9, Duna 5, Bop/Dres/Eeloo/Ike/Laythe/Minmus/Moho/Tylo/Vall 2 each, Eve/Gilly/Pol 1 each (`AnomalySourceTests.Install_AnomalyCountsPerBody`). The 15 `Randolith` share one stored direction (docs/17 13.7), so they sit at the same latitude and longitude on every body.

## 3. Built

- `sim/Scanning/AnomalySource.cs`: `SurfaceAnomaly` (id `Body/Name`, latitude, geodetic and elevation-convention longitude, altitude), `AnomalyCatalogue.FromInstall`, `OfBody`, `Find`, `Reveal` (Hidden, Known, Detailed) and `Revealed`. Known = the one-degree cell under it covered for bit 16, Detailed = also bit 32 (`Known = isCovered(..., Anomaly)`, `Detail = isCovered(..., AnomalyDetail)`, SCANdata.cs, `[P]`). The scan grid is in the elevation-convention longitude (docs/17), the map shows geodetic.
- `DemoFreePlaySession.Anomalies.cs`: `SurfaceObjectReader` (set by `FlightSessionBootstrap`), `Anomalies`, `AnomalyRevealOf`, `ScanMapAnomalies(body)`.
- Big map (`ScanMapWindow.cs`): a ring and a "?" for a known anomaly, its name once detailed.

## 4. Contract Configurator hook

Not wired. The query (`Anomalies.OfBody`, `Reveal`) is the data an `AnomalySurveyor` provider needs; `sim/Contracts` is not touched (plan 1405 owns it). A provider line in `ConfigWorld` is a follow-up.

## 5. Not done

Anomaly detection by the stock KerbNet; hover readout; the instruments panel's nearest anomaly (S7) can read `Anomalies` as it is.
