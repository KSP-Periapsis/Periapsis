# STATUS — implementer report

**Brief:** `NEXT.md` (Headless atmosphere + patch needsMod)  
**Date:** 2026-08-09  
**Prior:** dual-mode handoff + StagePriority accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 94 data + 194 sim green; next brief is thruster MODULE + activate-stage-at.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `content/fixtures/needsmod-base.cfg` | base PART for gated patch fixture |
| `content/fixtures/needsmod-patch.cfg` | `@PATCH` with `needsMod = DemoMod` |
| `tests/.../HeadlessAtmosphereTests.cs` | body atm, low/high alt coast, error path |

### Changed

| Path | Change |
|---|---|
| `tools/Headless/Program.cs` | `--atmosphere`; body `ExponentialAtmosphere` + synthetic aero |
| `data/Patch/PatchDocument.cs` | parse `needsMod` (repeated keys + comma-list) |
| `data/Patch/PatchEngine.cs` | `presentMods` gate; `SkippedPatches` on result |
| `data/README.md`, `content/README.md`, `README.md` | docs |
| `tests/.../PatchEngineTests.cs` | needsMod unit + fixture tests |

### Policies

**Atmosphere (Headless):**  
- Default physics remains vacuum.  
- `--atmosphere` loads atm from body catalogue; **error** if body lacks atm fields.  
- Synthetic aero: Cd **0.2**, A **0.001** m² (stable at demo circular speeds with dt≈1 s).  
- Above `atmTop` → ρ=0 (vacuum-like).

**needsMod:**  
- Syntax: `needsMod = Name` and/or `needsMod = A,B` (comma-list); repeated keys AND-combined.  
- All required mods must be in `presentMods` (ordinal).  
- Default / null / empty `presentMods` ⇒ gated patches **skip** (safe).  
- Skip reason on `PatchApplyResult.SkippedPatches`.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 15 --dt 1 --physics --no-handoff --atmosphere --alt 15000 --burn-seconds 0
dotnet run --project tools/Headless -- --steps 30 --dt 1 --physics --burn-seconds 5
```

**Counts:** data 94 + sim 194 = **288** (orchestrator re-ran: 0 failed).

## 3. Doc gaps

| Topic | Note |
|---|---|
| Stock drag cubes / atm curves | Out of scope; synthetic Cd·A only. |
| Full ModuleManager | Out of scope; `needsMod` is first-party only. |

## 4. Skipped

- Stretch A (`--activate-stage-at`)  
- Stretch B (thruster from PART MODULE)  
- Stretch C (`forbidsMod`)  

Primary acceptance only.
