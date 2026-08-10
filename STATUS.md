# STATUS — implementer report

**Brief:** `NEXT.md` (undock CLI + SOI transition report)  
**Date:** 2026-08-10  
**Prior:** FLIGHTSTATE save/load accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-10) — 94 data + 228 sim green; next brief is `forbidsMod` + Headless thermal.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `tests/.../HeadlessUndockSoiTests.cs` | dock→undock, skip path, SOI report, LEO stable |

### Changed

| Path | Change |
|---|---|
| `tools/Headless/Program.cs` | `--try-undock`, `--undock-at/fraction/sep`; SOI printer; `body=` on sample lines |
| `README.md`, `content/README.md` | undock + SOI docs |

### Policies

**Undock (bookkeeping only — not decoupler impulse):**  
- Requires prior **dock success this session**; otherwise one-time `undock: skipped (no prior dock this session)`.  
- Once when `UT ≥ --undock-at` (default 0).  
- Defaults: fraction **0.5**, sep **10 m**.  
- Step order: **dock, then undock**.  
- stderr success: `undock: ok newIndex=… vessels=N`.

**SOI:** after rails step, if primary `DominantBodyId` changes → stderr `soi: UT=… body=A -> body=B`. Sample lines include `body=`. No spam on single-body LEO (body stays 2).

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 8 --dt 1 --alt 200000 --target-alt 200000 --target-phase-deg 0 --try-dock --dock-distance 1000 --try-undock --undock-at 4 --save out/after-undock.cfg
dotnet run --project tools/Headless -- --steps 20 --dt 1 --alt 200000
```

**Counts:** data 94 + sim 228 = **322** (orchestrator re-ran: 0 failed).

## 3. Doc gaps

| Topic | Note |
|---|---|
| Soft-dock / impulse undock | Out of scope. |
| Automated moon transfer | Out of scope; SOI report unit-tested. |

## 4. Skipped

- Stretch A (`forbidsMod`)  
- Stretch B (fixture moon SOI intercept)  
- Stretch C (undock without dock inventory split)  

Primary acceptance only.
