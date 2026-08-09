# STATUS — implementer report

**Brief:** `NEXT.md` (PART RESOURCE → inventory + Headless physics burn)  
**Date:** 2026-08-09  
**Prior:** demo craft + flowMode accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 90 data + 182 sim green; next brief is dual-mode handoff + staged StagePriority.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `sim/Craft/CraftResourceBuilder.cs` | PART `RESOURCE` → tanks; density map; unknown → 1.0 + warning |
| `content/demo-resources.cfg` | `LiquidFuel` density 0.005 |
| (tests) wet inventory + Headless physics burn | see below |

### Changed

| Path | Change |
|---|---|
| `content/demo-parts.cfg` | `demo.fuelTank` RESOURCE LiquidFuel 80/80 |
| `sim/Vessel/CraftSpawn.cs` | wet inventory via builder; `resourceDensities`; warnings on result |
| `tools/Headless/Program.cs` | `--physics`, `--burn-seconds`, `--resources`; mass/prop lines |
| `content/README.md`, `README.md` | wet content + thruster constants |
| `tests/.../DemoCraftContentTests.cs` | wet mass 5.9; unknown density; spawn tanks |
| `tests/.../HeadlessCraftSmokeTests.cs` | wet rails mass; physics burn prop drop |

### Policies

- Dry mass = sum of PART `mass` (unchanged).  
- Tanks: craft PART instance order, then RESOURCE order; instance RESOURCE children override definition.  
- Unknown resource density = **1.0** + warning string (no throw).  
- Headless physics: vacuum only (no atmosphere this brief).  
- Thruster (fixed): `LiquidFuel`, Isp **250** s, ṁ **0.02** kg/s, prograde while firing.

Demo wet: dry **5.5** + 80×0.005 = prop **0.4** → wet **5.9**.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 10 --dt 1 --physics --burn-seconds 5
```

**Counts:** data 90 + sim 182 = **272** (orchestrator re-ran: 0 failed).

Expect mass drop during first 5 s (e.g. 5.90 → 5.80) then coast at constant prop.

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Full `flowMode` graph | docs/09 Q4 | Still open. |
| Stock body µ | docs/09 Q1 | Still open. |

## 4. Skipped

- Stretch A (`--flow-mode StagePriority` + staged tanks)  
- Stretch B (`needsMod` gate)  
- Stretch C (physics → rails handoff after burn)  

Primary acceptance only.
