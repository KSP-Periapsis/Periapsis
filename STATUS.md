# STATUS — implementer report

**Brief:** `NEXT.md` (hyperbola + synthetic SOI domain)  
**Date:** 2026-08-09  
**Prior:** sim skeleton accepted (frames + elliptical two-body)  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — `dotnet test` 21 sim + 44 data green; next brief is ORBIT bridge + rails step.

## 1. Paths added/changed

### Changed

| Path | Change |
|---|---|
| `sim/Orbit/TwoBody.cs` | Hyperbola state↔elements + propagate; `ExcessSpeed`, `SpecificEnergy`, `ReelementiseAbout`; ellipse path preserved |
| `sim/README.md` | Hyperbola + SOI notes |
| `README.md` | (status table if still accurate from prior) |

### Added

| Path | Role |
|---|---|
| `sim/Bodies/BodyRecord.cs` | Id, μ, R_SOI, ParentId |
| `sim/Bodies/SphereOfInfluence.cs` | `SelectDominant`, `TransitionToBody` |
| `tests/Periapsis.Sim.Tests/HyperbolaTests.cs` | Round-trip, \(v_\infty\)/energy, outbound propagate |
| `tests/Periapsis.Sim.Tests/SphereOfInfluenceTests.cs` | P/C hierarchy, enter/exit, continuous re-elementise |

### Conventions

- Hyperbolic \(a < 0\), \(e > 1\); mean anomaly via hyperbolic anomaly \(F\).
- SOI tests: parent at origin, **child fixed offset** in parent-inertial (no ephemeris).
- Internal angles still radians; save-boundary ° helpers unchanged.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install path. Synthetic μ (Earth-like textbook for hyperbola; separate synthetic P/C μ for SOI).

Expected: prior data tests + prior ellipse tests + new hyperbola + SOI tests all green.

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Stock body μ / R_SOI | `docs/09` §1.2 | Still open; synthetic only. |
| SOI hysteresis | `docs/09` §2.3 | `[H]` — not implemented. |
| Parabolic \(e \approx 1\) | `docs/09` §2.2 | Explicitly rejected; universal-variable path not built. |
| Sibling / multi-moon depth ties | `docs/09` §2.3 | Brief limited to one parent + one child. |
| Body velocity on transition | `docs/09` §2.3 | API accepts body velocity; fixed-offset fixture uses zero. |

## 4. Skipped

- Stretch A (second child / siblings)  
- Stretch B (`ORBIT` DTO from config)  
- Stretch C (rails step loop)  
- Atmosphere, aero, thermal, resources  
- Unity  
- Stock catalogue load  
- Residual `.mu`  
- Observation queue  

Primary acceptance only.
