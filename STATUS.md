# STATUS — implementer report

**Brief:** `NEXT.md` (staging + multi-tank drain + ascent smoke)  
**Date:** 2026-08-09  
**Prior:** simple atmosphere + drag accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 98 sim + 44 data green; next brief is config catalogues + time to true anomaly.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `tests/.../StagingAndDrainTests.cs` | multi-tank order + jettison |
| `tests/.../AscentSmokeTests.cs` | synthetic ascent composition smoke |

### Changed

| Path | Change |
|---|---|
| `sim/Resources/ResourceInventory.cs` | list-order multi-tank `Drain`; `PropellantMass`; `Jettison` |
| `sim/Physics/PoweredPhysics.cs` | thruster uses sum of matching tanks; drain walks order |
| `sim/README.md` | drain order, staging, ascent smoke notes |
| `README.md` | status row |

### Policies

- Multi-tank drain: **list order**, empty earlier tanks first (same resource name).
- `Jettison`: dry mass drop + optional tank index removal; remaining dry mass **> 0**.
- Staging is **bookkeeping only** (no part graph).
- Ascent smoke: synthetic μ/R/atm/Isp; circularise at current r after handoff.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install.

**Counts:** data 44 + sim 98 = **142** (prior 92 sim + 5 staging/drain + 1 ascent).

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Stock staging / decouplers | `docs/09` §2.8–§2.9 | Open; bookkeeping only. |
| `flowMode` vessel search | `docs/09` Q4 | Still open. |
| Stock atmospheres / body catalogue | `docs/09` Q1 | Still open. |

## 4. Skipped

- Stretch A (tabular density)  
- Stretch B (sibling moon SOI)  
- Stretch C (RESOURCE_DEFINITION parse)  
- Part attachment graph, heating, Unity, residual `.mu`  

Primary acceptance only.
