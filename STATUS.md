# STATUS — implementer report

**Brief:** `NEXT.md` (multi-vessel Headless + range print + try-dock)  
**Date:** 2026-08-09  
**Prior:** Hohmann CLI accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 94 data + 215 sim green; next brief is Headless FLIGHTSTATE save/load.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `tests/.../HeadlessMultiVesselTests.cs` | 2 vessels, phase distance, dock, physics error |

### Changed

| Path | Change |
|---|---|
| `tools/Headless/Program.cs` | `--target-alt`, `--target-phase-deg`, `--try-dock`, dock thresholds; relative sample fields |
| `README.md`, `content/README.md` | multi-vessel docs |

### Policies

- **`--target-alt`:** second circular rails vessel named `Target`; phase via **mean anomaly** offset in degrees (circular ⇒ MA ≈ true anomaly).  
- Rails-only multi-vessel; error with `--physics`.  
- Primary remains demo craft / probe; Δv / Hohmann still affect **primary only**.  
- Sample lines: `range=` (m), `relSpeed=` (m/s), `phaseDeg=` when 2 vessels.  
- stderr once: `vessels: 2 primary=… target=…`.  
- **`--try-dock`:** after each rails step, `World.TryDock(0,1)`; default max distance **1000 m**, max rel speed **50 m/s**. Success once: `dock: ok`. End status if never: `dock: not in range`.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 15 --dt 10 --alt 200000 --target-alt 200000 --target-phase-deg 45
dotnet run --project tools/Headless -- --steps 5 --dt 1 --alt 200000 --target-alt 200000 --target-phase-deg 0 --try-dock --dock-distance 1000
```

**Counts:** data 94 + sim 215 = **309** (orchestrator re-ran: 0 failed).

## 3. Doc gaps

| Topic | Note |
|---|---|
| Automated rendezvous | Out of scope. |
| Soft-dock physics | Bookkeeping dock only. |

## 4. Skipped

- Stretch A (Hohmann + range before/after)  
- Stretch B (`forbidsMod`)  
- Stretch C (FLIGHTSTATE write)  

Primary acceptance only.
