# STATUS — implementer report

**Brief:** `NEXT.md` (resources + rocket-equation thrust)  
**Date:** 2026-08-09  
**Prior:** point-mass physics + rails handoff accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 82 sim + 44 data green; next brief is simple atmosphere + drag.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `sim/Resources/ResourceDefinition.cs` | name + density |
| `sim/Resources/ResourceTank.cs` | amount / max; contents mass |
| `sim/Resources/ResourceInventory.cs` | dry mass + tanks; `m = m_dry + Σρq` |
| `sim/Resources/SimpleThruster.cs` | Isp, ṁ, g0, direction |
| `sim/Physics/PoweredPhysics.cs` | burn + split empty + coast |
| `tests/.../ResourceMassTests.cs` | mass coupling |
| `tests/.../PoweredPhysicsTests.cs` | rocket eq, energy, empty, session |

### Changed

| Path | Change |
|---|---|
| `sim/Physics/PhysicsIntegrator.cs` | allow μ = 0 (no gravity) |
| `sim/Physics/FlightSession.cs` | `AdvancePowered` |
| `sim/README.md` | mass + thrust policy |
| `README.md` | status row |

### Policies documented

- Dry mass must be **> 0** (throw at construction).
- Mid-step empty: **split** fire until empty, then coast.
- `a_thrust` uses mass at **start of burn segment**.
- `flowMode` vessel routing **not** implemented.
- `g0 = 9.80665` SI design constant (not stock-claimed).

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install.

**Counts:** data 44 + sim 82 = **126**, all green.

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| `flowMode` algorithms | `docs/09` Q4 / §2.9 | Still open; local tank only. |
| Stock density units (tonne vs kg) | `docs/09` §1.6 / SI note | Tests use kg/unit SI; no stock table load. |
| Atmosphere curve Isp | `docs/09` | Vacuum Isp only. |
| Stock body catalogue | `docs/09` §1.2 | Still open. |

## 4. Skipped

- Stretch A (parse RESOURCE_DEFINITION snippet)  
- Stretch B (sibling moons)  
- Stretch C (multi-tank drain order beyond first match)  
- Cross-feed, staging, aero, Unity, residual `.mu`  

Primary acceptance only.
