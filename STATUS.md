# STATUS — implementer report

**Brief:** `NEXT.md` (multi-step rails + impulsive Δv + situation)  
**Date:** 2026-08-09  
**Prior:** ORBIT bridge + single rails step accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 46 sim + 44 data green; next brief is orbital local frame + manoeuvre node.

## 1. Paths added/changed

### Changed

| Path | Change |
|---|---|
| `sim/Vessel/RailsPropagator.cs` | `Propagate`, `ApplyImpulsiveDeltaV`; shared rebind helper |
| `sim/README.md` | multi-step, Δv frame, situation rules |
| `README.md` | status rows |

### Added

| Path | Role |
|---|---|
| `sim/Orbit/OrbitSituation.cs` | `BoundEllipse` / `Escaping` / `Other` classifier |
| `tests/.../PropagateRailsTests.cs` | small vs large steps, SOI mid-interval, no-op / errors |
| `tests/.../ImpulsiveDeltaVTests.cs` | prograde a↑, retrograde peri↓, ±Δv round-trip, r continuous |
| `tests/.../OrbitSituationTests.cs` | elements + energy classification |

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install. Synthetic catalogues only.

**Counts:** data 44 + sim 46 = **90**, all green.

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Save `sit` token mapping | `docs/09` §1.3 | Classifier uses neutral names; no `ORBITING`/`ESCAPING` string bridge yet. |
| Suborbital via atmosphere height | `docs/09` §1.3 / §2.5 | Omitted; no optional `R`/`h_atm` on `BodyRecord` this brief. |
| Vessel-local Δv basis | `docs/09` §2.10 | Spec mentions local frame; we apply **inertial** Δv only. |
| Body ephemeris during multi-step | `docs/09` §2.3 | Fixed position map for whole interval. |
| Stock μ / catalogue | `docs/09` §1.2 | Still open. |

## 4. Skipped

- Stretch A (prograde/normal/radial burn basis)  
- Stretch B (sibling moons)  
- Stretch C (serialize vessel after burn — `ToOrbitNode` already exists on vessel)  
- Continuous thrust / physics  
- Atmosphere, aero, resources  
- Unity  
- Residual `.mu`  

Primary acceptance only.
