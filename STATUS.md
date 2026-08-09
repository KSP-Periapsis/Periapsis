# STATUS — implementer report

**Brief:** `NEXT.md` (simple thermal heating)  
**Date:** 2026-08-09  
**Prior:** save write-back + undock accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 65 data + 161 sim green; next brief is localization dictionary.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `sim/Thermal/ThermalProfile.cs` | C (J/K), area, ε, T_max, α |
| `sim/Thermal/ThermalState.cs` | T, sticky IsFailed |
| `sim/Thermal/ThermalModel.cs` | P_conv, P_rad, Euler step |
| `tests/.../ThermalModelTests.cs` | vacuum cool, air heat, fail, smoke |

### Changed

| Path | Change |
|---|---|
| `sim/Physics/PoweredPhysics.cs` | `StepCoastThermal` |
| `sim/README.md` | thermal formulae |
| `README.md` | status row |

### Policies

- Synthetic only; not stock Physics.cfg thermal.
- \(C\) = absolute J/K; \(k_{\mathrm{conv}}\) default \(10^{-4}\); \(T_{\min}=3\,\mathrm{K}\).
- \(A_{\mathrm{ref}}\) from aero area when set, else radiating area.
- Overheat → sticky fail; does not destroy vessel or block rails.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install.

**Counts:** data 65 + sim 161 = **226** (prior 156 + 5 thermal).

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Stock thermal / shock tables | docs/09 §2.7 | Open; simple model only. |
| Ablator / multi-part conduction | — | Out of scope. |

## 4. Skipped

- Stretch A (solar heating)  
- Stretch B (CLI sfs-vessels)  
- Stretch C (sit from OrbitSituation)  

Primary acceptance only.
