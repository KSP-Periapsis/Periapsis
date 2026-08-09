# STATUS — implementer report

**Brief:** `NEXT.md` (Headless `--hohmann-to-alt`)  
**Date:** 2026-08-09  
**Prior:** impulsive Δv accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 94 data + 208 sim green; next brief is multi-vessel Headless.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `tests/.../HeadlessHohmannTests.cs` | 200→400 km, physics/dv error, SOI reject |

### Changed

| Path | Change |
|---|---|
| `tools/Headless/Program.cs` | `--hohmann-to-alt`; plan/execute; stderr summary |
| `sim/World/World.cs` | `SetUniversalTime` after multi-burn UT advance |
| `README.md`, `content/README.md` | Hohmann CLI docs |

### Policies

- Rails only; error with `--physics` or non-zero `--dv-*`.  
- Target radius `r2 = R + hohmann-to-alt`; reject alt &lt; 0, r2 outside SOI.  
- Near-circular departure via `HohmannPlanner` (`e ≤ 1e-6`).  
- Both burns via `HohmannPlanner.Execute` / manoeuvre helpers.  
- stderr: `hohmann: r1=… r2=… dv1=… dv2=… dt=…` then `orbit: UT=… sma=… e=… sit=…`  
- World clock synced to vessel UT after transfer so further `--steps` work.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 10 --dt 1 --alt 200000 --hohmann-to-alt 400000
```

**Counts:** data 94 + sim 208 = **302** (orchestrator re-ran: 0 failed).

Expect SMA ≈ 1_000_000 m (R=600 km + 400 km), small e, `sit=BoundEllipse`.

## 3. Doc gaps

| Topic | Note |
|---|---|
| Phase-wait / multi-vessel | Out of scope this brief (next). |
| Finite-burn Hohmann | Out of scope. |

## 4. Skipped

- Stretch A (`--hohmann-to-radius`)  
- Stretch B (phase-wait)  
- Stretch C (`forbidsMod`)  

Primary acceptance only.
