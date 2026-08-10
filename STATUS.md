# STATUS — implementer report

**Brief:** `NEXT.md` (F1 free-play surface / pad spawn)  
**Date:** 2026-08-10  
**Prior:** forbidsMod + thermal accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-10) — 98 data + 238 sim green; next brief is F2 rails time warp.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `tests/.../SurfaceSpawnTests.cs` | ToSurface, Headless loft, incompatibilities, Landed |

### Changed

| Path | Change |
|---|---|
| `sim/Vessel/CraftSpawn.cs` | `ToSurface`, `SurfacePhysicsState`, pad clearance 2 m |
| `sim/Orbit/OrbitSituation.cs` | `Landed` + surface-aware classify |
| `sim/Resources/SimpleThruster.cs` | `aimRadialOut` for pad loft |
| `sim/Physics/FlightSession.cs` | `FromPhysics` for v=0 pad |
| `tools/Headless/Program.cs` | `--surface`; radial thrust; sit=Landed |
| `content/demo-parts.cfg` | massFlow 0.025 (T/W for pad loft) |
| `SANDBOX.md` | F1 **done** |
| READMEs | free-play surface docs |

### Policies

- **Pad:** `R + 2 m` on +X, non-rotating body; physics uses **v = 0**; rails bookkeeping is circular elements at pad radius (Kepler coast is not the pad model).  
- **`--surface`:** free-play spawn mode only (not a mission). Ignores `--alt` for radius. Incompatible with `--dv-*`, `--hohmann-to-alt`, `--target-alt`, `--load`.  
- **Physics burn:** radial-out (“up”) while firing.  
- **sit=Landed:** alt &lt; 50 m and speed &lt; 5 m/s (or surface-spawn rails display).  
- Default without `--surface`: circular orbit at `--alt` unchanged.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --surface --steps 5 --dt 1
dotnet run --project tools/Headless -- --surface --physics --no-handoff --atmosphere --burn-seconds 20 --steps 25 --dt 1
```

**Counts:** data 98 + sim 238 = **336** (orchestrator re-ran: 0 failed).

## 3. Doc gaps

| Topic | Note |
|---|---|
| Planetary rotation / launch sites | Out of scope (toy pad). |
| Gravity turn autopilot | Out of scope. |

## 4. Skipped

None required.
