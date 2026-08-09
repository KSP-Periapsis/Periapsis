# STATUS — implementer report

**Brief:** `NEXT.md` (config catalogues + time to true anomaly)  
**Date:** 2026-08-09  
**Prior:** staging + multi-tank drain + ascent smoke accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 110 sim + 44 data green; next brief is relative phase + Hohmann intercept timing.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `sim/Config/ResourceDefinitionConfig.cs` | `RESOURCE_DEFINITION` → `ResourceDefinition` |
| `sim/Config/BodyCatalogueConfig.cs` | Periapsis `BODY` nodes → catalogue + optional atm |
| `sim/Orbit/TrueAnomalyTiming.cs` | next true-anomaly Δt (ellipse) |
| `tests/.../ResourceDefinitionConfigTests.cs` | parse one/two; missing name |
| `tests/.../BodyCatalogueConfigTests.cs` | hierarchy + atm sample |
| `tests/.../TrueAnomalyTimingTests.cs` | circular, half-period, consistency |
| `tests/.../CatalogueIntegrationTests.cs` | config → rails + timing smoke |

### Changed

| Path | Change |
|---|---|
| `sim/README.md` | catalogue keys + true-anomaly policy |
| `README.md` | status rows |

### Policies

- Resource `density` = kg per resource unit (SI test convention).
- `BODY parent = 0` or absent → root (`ParentId = null`).
- Atmosphere on body requires `atmRho0` + `atmScaleHeight` + `atmTop` + `radius`.
- Time-to-ν: next future only; already at target → **Δt = 0**.
- No stock body numbers embedded as truth; snippets are fixtures.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install.

**Counts:** data 44 + sim 110 = **154** (prior 98 sim + 12 new).

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Stock body catalogue location | `docs/09` Q1 | Still open; Periapsis schema only. |
| Stock resource density units | `docs/09` §1.6 | SI kg/unit in sim; stock may differ. |
| Hyperbolic time-to-ν | — | Ellipse only this brief. |

## 4. Skipped

- Stretch A (tabular atmosphere from config)  
- Stretch B (CLI `--root` resource count)  
- Stretch C (sibling moon SOI via catalogue)  

Primary acceptance only.
