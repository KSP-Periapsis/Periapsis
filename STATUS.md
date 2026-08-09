# STATUS — implementer report

**Brief:** `NEXT.md` (Headless impulsive Δv + orbit snapshot)  
**Date:** 2026-08-09  
**Prior:** thruster MODULE + stage-at accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 94 data + 204 sim green; next brief is Headless Hohmann CLI.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `tests/.../HeadlessImpulsiveDvTests.cs` | SMA up, deferred dv-at, zero dv, physics error |

### Changed

| Path | Change |
|---|---|
| `tools/Headless/Program.cs` | `--dv-prograde/normal/radial`, `--dv-at`; orbit stderr snapshot |
| `sim/World/World.cs` | `ReplaceVessel` for post-burn rails update |
| `README.md`, `content/README.md` | impulsive Δv docs (m/s, P/N/R, rails-only) |

### Policies

- Impulsive Δv uses `RailsPropagator.ApplyImpulsiveDeltaVLocal` (orbital local P/N/R).  
- Apply **once** when `UT >= --dv-at` (default 0 = session start via `TryApplyImpulsiveDvIfDue` after create).  
- All three components 0 → no burn.  
- **`--physics` + non-zero Δv → error** (rails-only path).  
- stderr: `dv: applied prograde=… normal=… radial=… UT=…` then `orbit: UT=… sma=… e=… sit=…`.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 15 --dt 1 --dv-prograde 80 --dv-at 2
```

**Counts:** data 94 + sim 204 = **298** (orchestrator re-ran: 0 failed).

## 3. Doc gaps

| Topic | Note |
|---|---|
| Finite-burn ↔ impulsive match | Out of scope. |
| Multi-node manoeuvre queue | Out of scope. |

## 4. Skipped

- Stretch A (`--hohmann-to-alt`)  
- Stretch B (`forbidsMod`)  
- Stretch C (`--isp` / `--mass-flow` overrides)  

Primary acceptance only.
