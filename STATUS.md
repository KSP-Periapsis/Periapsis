# STATUS — implementer report

**Brief:** `NEXT.md` (save write-back + undock)  
**Date:** 2026-08-09  
**Prior:** multi-vessel world + dock capture accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 65 data + 156 sim green; next brief is simple thermal heating.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| (tests in `WorldTests`) | export round-trip; undock mass/sep |

### Changed

| Path | Change |
|---|---|
| `sim/World/World.cs` | `ToFlightStateTree`/`ToFlightSaveText`; `Undock`; part names/sit on vessel |
| `sim/README.md` | write-back + undock policy |
| `README.md` | status row |

### Policies

- Export: partial `FLIGHTSTATE` only (UT + VESSEL/ORBIT/PART); not full career GAME.
- ORBIT on export re-elementised at world UT so EPH matches clock.
- Missing part names → single PART `name = placeholder`.
- Undock: B gets `fractionMass` of dry + each tank amount; A keeps remainder; both dry &gt; 0.
- B position = A + radial × separation; re-elementise B only.
- No inventory → undock still clones B with offset.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install.

**Counts:** data 65 + sim 156 = **221** (prior 153 + 3 new tests).

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Full GAME write-back | docs/01 §12.4 | Still partial. |
| Soft dock ports | — | Out of scope. |

## 4. Skipped

- Stretch A (CLI sfs-vessels)  
- Stretch B (momentum-weighted dock)  
- Stretch C (sit from OrbitSituation)  

Primary acceptance only.
