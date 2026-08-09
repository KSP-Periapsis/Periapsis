# STATUS — implementer report

**Brief:** `NEXT.md` (simple atmosphere sample + drag force)  
**Date:** 2026-08-09  
**Prior:** resources + rocket-equation thrust accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 92 sim + 44 data green; next brief is staging + ascent smoke.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `sim/Aero/AtmosphereSample.cs` | density (+ optional p,T) |
| `sim/Aero/ExponentialAtmosphere.cs` | ρ0, H, h_top, R; SampleAltitude |
| `sim/Aero/AeroProfile.cs` | Cd, A |
| `sim/Aero/DragForce.cs` | \(a_d = F_d/m\) |
| `tests/.../AtmosphereAndDragTests.cs` | density, drag, energy, ballistic |

### Changed

| Path | Change |
|---|---|
| `sim/Physics/PhysicsIntegrator.cs` | RK4 with (r,v)-dependent extra accel; `StepWithAero` |
| `sim/Physics/PoweredPhysics.cs` | optional atmosphere/aero on steps |
| `sim/Physics/FlightSession.cs` | Advance / AdvancePowered pass aero |
| `sim/README.md` | atmosphere + drag formulae |
| `README.md` | status row |

### Policies

- Synthetic exponential only; **not** stock fidelity.
- \(h < 0\) → clamp \(\rho = \rho_0\); \(h \ge h_{\mathrm{top}}\) → \(\rho = 0\).
- \(v_{\mathrm{rel}}\) = body-relative inertial velocity; **no co-rotation**.
- \(a_{\mathrm{extra}} = a_{\mathrm{thrust}} + a_{\mathrm{drag}}\).

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install.

**Counts:** data 44 + sim 92 = **136** (expected after this brief).

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Stock atmosphere tables / body R, ρ | `docs/09` §1.2 / Q1 | Still open; synthetic only. |
| Atmosphere co-rotation | `docs/09` §2.5 `[P]` | Not implemented. |
| Drag cubes / lift / mach | `docs/09` §2.6 | Skeleton only; simple Cd·A. |
| Curve evaluation from Physics.cfg | `docs/01` §6 | Optional stretch; exponential used. |

## 4. Skipped

- Stretch A (tabular density)  
- Stretch B (RESOURCE_DEFINITION parse)  
- Stretch C (multi-tank order)  
- Heating, lift, Unity, residual `.mu`  

Primary acceptance only.
