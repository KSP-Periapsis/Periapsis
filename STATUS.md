# STATUS — implementer report

**Brief:** `NEXT.md` (ORBIT bridge + rails step)  
**Date:** 2026-08-09  
**Prior:** hyperbola + synthetic SOI accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 32 sim + 44 data green; next brief is multi-step rails + impulsive Δv.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `sim/Config/OrbitConfigMap.cs` | `ORBIT` node ↔ `OrbitalElements` (parse/write, §12.5 order) |
| `sim/Vessel/RailsVessel.cs` | Dominant id + elements + UT; factory from ORBIT text/node |
| `sim/Vessel/RailsPropagator.cs` | `Step`: propagate → SOI select → re-elementise |
| `tests/.../OrbitConfigMapTests.cs` | Units + parse/write round-trip (snippets only) |
| `tests/.../RailsStepTests.cs` | ¼-period ellipse, SOI cross, hyperbola smoke, zero-Δt |

### Changed

| Path | Change |
|---|---|
| `sim/Periapsis.Sim.csproj` | Project reference → `data` (config types only) |
| `sim/README.md` | Layering, ORBIT, rails frame notes |
| `README.md` | Status rows |

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install. Synthetic catalogue: parent id=1, child id=2, fixed child offset (as prior SOI fixture).

**Counts (this report):** data 44 + sim 32 = 76, all green.

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Stock body μ / REF table | `docs/09` §1.2 | Still open; `REF` binds to **synthetic** `BodyRecord.Id` only. |
| Body ephemeris while rails-stepping | `docs/09` §2.3 | Caller supplies positions; no built-in moon motion. |
| SOI hysteresis | `docs/09` §2.3 `[H]` | Not implemented. |
| Physics mode / warp thresholds | `docs/09` §2.4 | Rails only this brief. |
| Full `VESSEL`/`GAME` save load | `docs/01` §12.4 | Only `ORBIT` node mapped. |

## 4. Skipped

- Stretch A (multi-step rails loop)  
- Stretch B (sibling moons)  
- Stretch C (impulsive Δv)  
- Atmosphere, aero, thermal, resources  
- Unity  
- Residual `.mu`  
- Career save load  

Primary acceptance only.
