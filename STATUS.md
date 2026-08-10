# STATUS — implementer report

**Brief:** `NEXT.md` (F3 free-play decouple → debris vessel)  
**Date:** 2026-08-10  
**Prior:** F2 rails warp accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-10) — 98 data + 250 sim green; next brief is F4 multi-body free flight.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `tests/.../DecoupleTests.cs` | World.Decouple, Headless --decouple-at, undock gate |

### Changed

| Path | Change |
|---|---|
| `sim/World/World.cs` | `Decouple` → shared split with `-debris` name; Undock uses `-undock` |
| `tools/Headless/Program.cs` | `--decouple-at/fraction/sep`; craft inventory on World |
| `SANDBOX.md` | F3 **done** |
| `README.md`, `content/README.md` | free-play decouple vs try-undock |

### Policies

- **Decouple:** free-play bookkeeping split; **no prior dock**; suffix `-debris`.  
- **`--try-undock`:** unchanged — still requires prior dock this session.  
- **No auto `ActivateStage`** on decouple (use `--activate-stage-at` separately).  
- Rails only (`--physics` + `--decouple-at` → error).  
- Defaults: fraction **0.5**, sep **10 m**.  
- stderr: `decouple: ok newIndex=… vessels=N`. After split, `range=` when ≥2 vessels.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 8 --dt 1 --decouple-at 2 --decouple-sep 15
```

**Counts:** data 98 + sim 250 = **348** (orchestrator re-ran: 0 failed).

## 3. Doc gaps

| Topic | Note |
|---|---|
| Jointed decoupler impulse | Out of scope. |
| Stage-aware tank→debris map | Fraction split only. |

## 4. Skipped

None required.
