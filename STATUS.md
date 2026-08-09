# STATUS — implementer report

**Brief:** `NEXT.md` (PART catalogue + craft dry mass + CLI)  
**Date:** 2026-08-09  
**Prior:** minimal `.craft` document accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 60 data + 124 sim green; next brief is attachment nodes + craft orbit spawn.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `data/Parts/PartDefinition.cs` | name, mass, title, category + full node |
| `data/Parts/PartCatalogue.cs` | FromText / file / directory walk |
| `data/Craft/CraftMassEstimate.cs` | dry-mass sum + missing names |
| `data/Craft/CraftCorpus.cs` | craft file walk + summarize |
| `tests/.../PartCatalogueTests.cs` | name/mass, skip missing name, multi, autoLOC |
| `tests/.../CraftMassEstimateTests.cs` | sum + missing |
| `tests/.../CraftCorpusTests.cs` | temp-root pass/fail |

### Changed

| Path | Change |
|---|---|
| `tools/Validate/Program.cs` | `--mode craft` via CraftDocument; `--mode parts` |
| `data/README.md` | catalogue + CLI commands |
| `README.md` | status row |

### Policies

- PART without `name` → skip (not throw) in catalogue walks.
- Dry mass: sum catalogue `mass` only; no propellant.
- Craft CLI: fail == 0 → exit 0; reports total parts on pass files.
- Parts CLI: isolates per-cfg errors; does not abort whole walk.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

Install (optional):

```powershell
dotnet run --project tools/Validate -- --root "<install>" --mode craft
dotnet run --project tools/Validate -- --root "<install>" --mode parts
```

**Counts:** data 60 + sim 124 = **184** (prior 53 data + 7 new).

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Stock mass unit (tonne vs kg) | docs/01 / 09 | Sum as written; no conversion claim. |
| Craft → flight spawn | docs/01 §12.6 | Still later. |

## 4. Skipped

- Stretch A (part-count histogram on craft mode) — total parts reported only  
- Stretch B (resource mass on craft)  
- Stretch C (RailsVessel from mass)  

Primary acceptance only.
