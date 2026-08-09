# STATUS — implementer report

**Brief:** `NEXT.md` (point-mass physics + rails handoff)  
**Date:** 2026-08-09  
**Prior:** preview manoeuvre + Hohmann accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 73 sim + 44 data green; next brief is resources + rocket-equation thrust.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `sim/Physics/PhysicsState.cs` | r,v,UT,dominant,mass; rails convert |
| `sim/Physics/PhysicsIntegrator.cs` | RK4; \(a_g + a_{\mathrm{extra}}\) |
| `sim/Physics/HandoffPolicy.cs` | synthetic design constants |
| `sim/Physics/FlightMode.cs` | Rails / Physics |
| `sim/Physics/FlightSession.cs` | dual-mode Advance, EnterPhysics, handoff, SOI rebind |
| `tests/.../PhysicsIntegratorTests.cs` | circular drift, vs rails, thrust energy |
| `tests/.../FlightSessionTests.cs` | handoff, thrust, SOI under physics |

### Changed

| Path | Change |
|---|---|
| `sim/Bodies/BodyRecord.cs` | optional `EquatorialRadius` for altitude gate |
| `sim/README.md` | integrator + handoff table |
| `README.md` | status row |

### Documented tolerances / constants (synthetic)

| Item | Value |
|---|---|
| RK4 circular radius after 3 periods, \(dt=T/200\) | rel error \(< 5\times10^{-4}\) |
| Physics vs rails coast \(T/20\), 50 steps | rel position \(< 10^{-3}\) |
| `PhysicsToRailsMaxExtraAccel` | \(10^{-6}\) m/s² |
| `CoastStepsRequired` | 1 (default) |
| `MinAltitudeForRails` | 0 m (default); gate only if R set |

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install.

**Counts:** data 44 + sim 73 = **117**, all green.

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Stock warp / handoff thresholds | `docs/09` §2.4 `[H]` | We use explicit synthetic policy only. |
| Atmosphere / aero in physics | `docs/09` §2.5–§2.6 | Out of scope this brief. |
| Body ephemeris during physics | `docs/09` §2.3 | Fixed positions; same as rails tests. |
| Stock μ catalogue | `docs/09` §1.2 | Still open. |

## 4. Skipped

- Stretch A (Isp thrust with \(\dot m\))  
- Stretch B (sibling moons)  
- Stretch C (bi-elliptic helper)  
- Atmosphere, joints, Unity, residual `.mu`  

Primary acceptance only.
