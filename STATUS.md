# STATUS — implementer report

**Brief:** `NEXT.md` (F4 multi-body free flight / moon SOI)  
**Date:** 2026-08-10  
**Prior:** F3 free-play decouple accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-10) — 98 data + 257 sim green; next brief is F5 session status block.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `sim/Bodies/BodyLayout.cs` | static demo hierarchy centres (root/planet/moon) |
| `tests/.../MultiBodyFreeFlightTests.cs` | layout, SOI select, body 3, near-body |

### Changed

| Path | Change |
|---|---|
| `tools/Headless/Program.cs` | full multi-body World + layout; `--near-body`; MuOf/RadiusOf |
| `SANDBOX.md` | F4 **done** |
| `README.md`, `content/README.md` | multi-body free-play docs |

### Policies

- **Layout (static, free-play):** root @ origin; planet `(12e6,0,0)`; moon = planet + `(5e6,0,0)`.  
- Headless loads **all** demo bodies with parent links + this layout (not single body at 0).  
- **`--body 3`:** circular spawn about moon; samples `body=3`.  
- **`--near-body 3`:** free-play re-place primary on circular orbit about moon (after normal spawn); reports SOI if 2→3. Not a mission.  
- Vessel relative states use dominant-body µ/radius for samples.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --body 3 --alt 50000 --steps 10 --dt 1
dotnet run --project tools/Headless -- --near-body 3 --steps 5 --dt 1
```

**Counts:** data 98 + sim 257 = **355** (orchestrator re-ran: 0 failed).

## 3. Doc gaps

| Topic | Note |
|---|---|
| Moving moon ephemeris | Out of scope; static layout. |
| Guided moon intercept | Out of scope (free placement only). |

## 4. Skipped

None required.
