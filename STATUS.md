# STATUS — implementer report

**Brief:** `NEXT.md` (Headless FLIGHTSTATE `--save` / `--load`)  
**Date:** 2026-08-09  
**Prior:** multi-vessel Headless accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-10) — 94 data + 222 sim green; next brief is undock CLI + SOI change report.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `tests/.../HeadlessSaveLoadTests.cs` | save parse, two-vessel, round-trip, errors, post-dock |

### Changed

| Path | Change |
|---|---|
| `tools/Headless/Program.cs` | `--save`, `--load`; `SaveFlightState`; load path in `Create` |
| `README.md`, `content/README.md` | partial FLIGHTSTATE docs |

### Policies

- **`--save <path>`:** end of run; `World.ToFlightSaveText()`; create parent dirs; stderr `save: … vessels=N UT=…`.  
- **`--load <path>`:** `World.FromFlightSave` + demo body catalogue for µ/REF; rails-only.  
- Exclusive with `--craft`, `--probe`, `--target-alt`, `--physics`.  
- Partial FLIGHTSTATE only (UT + VESSEL/ORBIT) — **not** stock career `.sfs`.  
- Multi-vessel saves include all vessels; post-dock save has one vessel.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 5 --dt 1 --save out/demo-flight.cfg
dotnet run --project tools/Headless -- --load out/demo-flight.cfg --steps 5 --dt 1
dotnet run --project tools/Headless -- --steps 3 --dt 1 --target-alt 200000 --target-phase-deg 15 --save out/two.cfg
```

**Counts:** data 94 + sim 222 = **316** (orchestrator re-ran: 0 failed).

## 3. Doc gaps

| Topic | Note |
|---|---|
| Full career GAME tree | Out of scope. |
| Physics resume from save | Out of scope (rails-only load). |

## 4. Skipped

- Stretch B (`forbidsMod`)  
- Stretch C (explicit range after load steps — covered lightly in round-trip)  
- Stretch A (post-dock save) — covered by unit test  

Primary acceptance only.
