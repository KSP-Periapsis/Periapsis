# STATUS — implementer report

**Brief:** `NEXT.md` (demo craft + Headless spawn + minimal flowMode)  
**Date:** 2026-08-09  
**Prior:** demo content + OBJ + mu-mesh accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 90 data + 179 sim green; next brief is PART RESOURCE → inventory + Headless physics burn.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `content/demo-parts.cfg` | two PART defs (1.5 + 4.0 kg) |
| `content/demo-craft.craft` | two-part craft, links, CoM offset |
| `sim/Resources/ResourceFlowMode.cs` | NoFlow / AllVessel / StagePriority + token parse |
| `tests/.../DemoCraftContentTests.cs` | catalogue, dry mass, CoM, spawn step |
| `tests/.../FlowModeDrainTests.cs` | NoFlow / AllVessel / StagePriority |
| `tests/.../HeadlessCraftSmokeTests.cs` | Headless demo craft + probe |

### Changed

| Path | Change |
|---|---|
| `sim/Resources/ResourceTank.cs` | optional `Stage`, `FlowMode` |
| `sim/Resources/ResourceInventory.cs` | `CurrentStage`; mode-aware `Drain` / drain order |
| `sim/Physics/PoweredPhysics.cs` | optional `flowMode` (default AllVessel) |
| `sim/World/World.cs` | split preserves stage/flowMode |
| `tools/Headless/Program.cs` | `--craft` / `--parts` / `--bodies` / `--alt` / `--probe`; demo craft default |
| `content/README.md`, `README.md`, `sim/README.md` | docs |

### Policies (flowMode subset)

| Mode | Behaviour |
|---|---|
| `NoFlow` | vessel mode or per-tank: never supplies |
| `AllVessel` | list order among non-NoFlow matching tanks (default) |
| `StagePriority` | (1) `Stage == CurrentStage` list order; (2) `Stage < CurrentStage` higher stage first then list order; (3) higher stages last |

Token parse: `NO_FLOW`, `ALL_VESSEL`, `STAGE_PRIORITY_FLOW`; unknown → AllVessel + warning. Full stock graph still open (docs/09 Q4).

Demo content is **not** stock.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 5 --dt 1 --craft content/demo-craft.craft --parts content/demo-parts.cfg
```

**Counts:** data 90 + sim 179 = **269** (orchestrator re-ran: 0 failed).

Headless prints `mass: 5.5` once; vessel name `Demo Probe`; `sit=BoundEllipse`.

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Full `flowMode` graph | docs/09 Q4 | Still open; local subset only. |
| Stock body µ | docs/09 Q1 | Still open; demo only. |

## 4. Skipped

- Stretch A (Headless `--physics` short burn)  
- Stretch B (fixture `.mu` OBJ)  
- Stretch C (`needsMod` on patches)  

Primary acceptance only.
