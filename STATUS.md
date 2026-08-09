# STATUS — implementer report

**Brief:** `NEXT.md` (thruster from MODULE + `--activate-stage-at`)  
**Date:** 2026-08-09  
**Prior:** atmosphere + needsMod accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 94 data + 199 sim green; next brief is Headless impulsive Δv.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `sim/Craft/DemoEngineModule.cs` | parse `MODULE name=demo.engine`; fallback thruster |
| `tests/.../DemoEngineAndStageAtTests.cs` | module parse, Headless burn, stage-at |

### Changed

| Path | Change |
|---|---|
| `content/demo-parts.cfg` | `demo.probeCore` has `demo.engine` (isp 250, massFlow 0.02) |
| `tools/Headless/Program.cs` | thruster from module; `--activate-stage-at`, `--stage-dry-drop` |
| `content/README.md`, `README.md` | MODULE keys + stage-activate CLI |

### Policies

**Thruster:** first `MODULE { name = demo.engine }` in craft PART order → `SimpleThruster`. Missing → fallback LiquidFuel / 250 / 0.02 + stderr warning. Wet mass still **5.9**.

**`--activate-stage-at UT`:** after each step, once when `UT >=` threshold, call `Staging.ActivateStage` (default dry drop 0). stderr: `stage: A -> B tanks=N (was M) UT=…`. Works in physics (and rails-only path on world UT). Mid-burn staging: prefer `--no-handoff`.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 20 --dt 1 --physics --burn-seconds 5
dotnet run --project tools/Headless -- --steps 15 --dt 1 --physics --no-handoff --burn-seconds 10 --flow-mode StagePriority --activate-stage-at 5
```

**Counts:** data 94 + sim 199 = **293** (orchestrator re-ran: 0 failed).

## 3. Doc gaps

| Topic | Note |
|---|---|
| Stock ModuleEngines | Out of scope; first-party keys only. |

## 4. Skipped

- Stretch A (`--isp` / `--mass-flow` CLI)  
- Stretch B (`forbidsMod`)  
- Stretch C (impulsive `--dv-prograde`)  

Primary acceptance only.
