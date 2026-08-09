# STATUS — implementer report

**Brief:** `NEXT.md` (dual-mode handoff + StagePriority demo + ActivateStage)  
**Date:** 2026-08-09  
**Prior:** PART RESOURCE + physics burn accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 90 data + 189 sim green; next brief is Headless atmosphere + patch `needsMod`.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `sim/Resources/Staging.cs` | `ActivateStage` — drop tanks with `Stage > newStage` |
| `tests/.../HandoffAndStagingTests.cs` | handoff, StagePriority, ActivateStage |

### Changed

| Path | Change |
|---|---|
| `tools/Headless/Program.cs` | `FlightSession` dual-mode; `--no-handoff`, `--flow-mode`, `--stage` |
| `sim/Physics/FlightSession.cs` | `AdvancePowered(..., flowMode)` |
| `sim/Vessel/CraftSpawn.cs` | `currentStage` into inventory builder |
| `content/demo-parts.cfg` | two LiquidFuel tanks: stage 1 = 30, stage 0 = 50 |
| `content/README.md`, `README.md` | handoff + stages docs |
| existing Headless/demo tests | wet still 5.9; mass-drop uses `--no-handoff` |

### Policies

**Handoff:** after burn, coast with thruster off; `FlightSession.AdvancePowered` + `HandoffPolicy.Default` (1 coast step, |a| ≤ 1e-6). Further steps use rails Kepler.  
**stderr:** `mode: physics` at start; `mode: rails` once on transition.  
**`--no-handoff`:** stay in physics (debug / mass-drop tests).

**StagePriority:** demo spawn `CurrentStage = 1` (override `--stage`). Default thruster drain remains **AllVessel**; use `--flow-mode StagePriority` (or `STAGE_PRIORITY_FLOW`).

**ActivateStage:** `newStage = CurrentStage - 1` (if > 0); remove tanks with `Stage > newStage`; optional dry drop via `Jettison`.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 30 --dt 1 --physics --burn-seconds 5
dotnet run --project tools/Headless -- --steps 10 --dt 1 --physics --burn-seconds 3 --flow-mode StagePriority
```

**Counts:** data 90 + sim 189 = **279** (orchestrator re-ran: 0 failed).

Expect: mass drop for 5 s, then stderr `mode: rails`, stdout lines with `mode=Rails`.

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Full flowMode / crossfeed | docs/09 Q4 | Still open. |
| Stock staging tree | — | ActivateStage is bookkeeping only. |

## 4. Skipped

- Stretch A (`--activate-stage-at UT`)  
- Stretch B (`needsMod`)  
- Stretch C (atmosphere during Headless physics)  

Primary acceptance only.
