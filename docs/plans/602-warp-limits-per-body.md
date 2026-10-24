# 602: time-warp altitude limits per body

**Fixes:** owner report 2026-10-24 ("in a Mun orbit, 13 km by 24 km, unable to use 10x warp").

## Problem

`DemoFreePlaySession.ClampWarpRate` refused every rails rate (10x and up) below `SpaceBoundary.AltitudeMetres(body)`: 70 km for the
home body, a flat 20 km for any airless body under 400 km radius. The install stores a per-body list of eight altitudes
(`CelestialBody`, docs/16 section 9.4, one per rate of the original ladder 1, 5, 10, 50, 100, 1000, 10000, 100000: the rate is allowed from that
altitude up). The project never read it.

Install values (metres above sea level), read with `assetprobe atmovisual` (17 of 17 bodies, one hit each):

| Body | list |
|---|---|
| Mun | 0, 5000, 5000, 10000, 25000, 50000, 100000, 200000 |
| Kerbin (home) | 0, 30000, 30000, 60000, 120000, 240000, 480000, 600000 |

## Change

- `data/Scene/BodyWarpLimitsReader.cs` reads the list; `StockBodyConfigGenerator` writes `warpAltitudeLimits` per body.
- `BodyCatalogueConfig` parses it into `BodyRecord.WarpAltitudeLimits`.
- `SpaceBoundary.WarpAltitudeLimitMetres` / `WarpAllowedAt`: a ladder rate (1..1000 here: 10 -> third entry, 20 and 50 -> fourth, 100 and 200 -> fifth, 500 and 1000 -> sixth).
- `ClampWarpRate`: with limits, falls to the highest ladder rate the altitude allows (physics rates always); a body without limits (synthetic test body) keeps the old space-boundary rule.

## Outcome

Max allowed rate (requested 1000x), altitude above sea level:

| Body, altitude | before | after |
|---|---|---|
| Mun 3 km | 1x | 5x |
| Mun 13 km (owner's orbit) | 1x | 50x (10x allowed from 5 km, 50x from 10 km) |
| Mun 24 km | 1x | 50x |
| Mun 30 km | 1000x | 100x |
| home 25 km | 1x | 5x |
| home 35 km | 1x | 10x |
| home 100 km | 1000x | 50x |

Note the home body now follows the install: 100x needs 120 km, 1000x needs 240 km (before, anything above 70 km allowed everything). Tests: `WarpLimits602Tests`.
