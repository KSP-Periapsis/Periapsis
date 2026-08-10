# STATUS — implementer report

**Brief:** `NEXT.md` (F2 rails free-play time warp)  
**Date:** 2026-08-10  
**Prior:** F1 surface spawn accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-10) — 98 data + 245 sim green; next brief is F3 free-play decouple.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `sim/Time/TimeWarp.cs` | `EffectiveDeltaTime(dt, rate)`; rate ∈ [1, 1e6] |
| `tests/.../TimeWarpTests.cs` | scale, reject, Headless UT, physics error |

### Changed

| Path | Change |
|---|---|
| `tools/Headless/Program.cs` | `--warp`; rails `simDt = dt×rate`; `warp=` on samples |
| `SANDBOX.md` | F2 **done** |
| `README.md`, `content/README.md` | free-play warp docs |

### Policies

- **Rails only:** sim Δt per step = `dt × warp` (default **1**).  
- Rate must be **≥ 1** and **≤ 1e6**.  
- `--physics` + warp ≠ 1 → **error**.  
- Multi-vessel / `--load` rails: shared UT advances with effective dt.  
- stderr once when rate ≠ 1: `warp: rate=…`. Sample lines include `warp=` when ≠ 1.  
- UT gates (`dv-at`, undock-at, …) use **sim UT**; coarse warp may jump past a gate in one step.  
- Operator free-play control — **not** a mission timer.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 10 --dt 1 --warp 100
dotnet run --project tools/Headless -- --steps 5 --dt 1 --alt 200000 --target-alt 200000 --target-phase-deg 30 --warp 50
```

**Counts:** data 98 + sim 245 = **343** (orchestrator re-ran: 0 failed).

## 3. Doc gaps

| Topic | Note |
|---|---|
| Physics warp | Out of scope this brief. |
| Stock altitude warp limits | Out of scope. |

## 4. Skipped

None required.
