# STATUS — implementer report

**Brief:** `NEXT.md` (multi-vessel world + dock capture)  
**Date:** 2026-08-09  
**Prior:** flight-save VESSEL extract + docking proximity accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 65 data + 153 sim green; next brief is save write-back + undock.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `sim/World/World.cs` | shared UT, vessels, AdvanceRails, FromFlightSave, TryDock |
| `tests/.../WorldTests.cs` | advance, load, dock success/fail, pairs |

### Changed

| Path | Change |
|---|---|
| `sim/README.md` | world + dock capture policy |
| `README.md` | status row |

### Policies

- Shared `World.UT`; after advance all vessel UTs match.
- Fixed body position map for the advance interval.
- Dock success: merge inventories (dry sum + tanks A then B), remove B, keep **A’s** orbit.
- Unknown REF on save load → skip (listed on `SkippedUnknownRef`).
- No momentum-weighted re-elementise; no soft dock ports.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install.

**Counts:** data 65 + sim 153 = **218** (prior 147 + 6 world tests).

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Soft dock / port alignment | — | Out of scope. |
| Full GAME write-back | docs/01 §12.4 | Out of scope. |

## 4. Skipped

- Stretch A (CLI sfs-vessels)  
- Stretch B (momentum-weighted dock)  
- Stretch C (undock)  

Primary acceptance only.
