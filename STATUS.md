# STATUS — implementer report

**Brief:** `NEXT.md` (craft assembly poses + centre of mass)  
**Date:** 2026-08-09  
**Prior:** attachment nodes + craft orbit spawn accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 65 data + 137 sim green; next brief is flight-save VESSEL extract + docking proximity.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `sim/Math/Quat.cs` | unit quat; craft x,y,z,w; rotate/compose |
| `sim/Math/Pose.cs` | position + rotation compose |
| `sim/Craft/CraftAssembly.cs` | poses + CoM bookkeeping |
| `tests/.../QuatPoseTests.cs` | identity, 90°, compose, parse |
| `tests/.../CraftAssemblyTests.cs` | CoM fixtures + CoM spawn |

### Changed

| Path | Change |
|---|---|
| `data/Craft/CraftMassEstimate.cs` | `EstimateWetMass` |
| `sim/Vessel/CraftSpawn.cs` | `useAssemblyCom`; result includes assembly/CoM |
| `sim/README.md` / `data/README.md` | assembly + wet mass notes |
| `README.md` | status row |

### Policies

- Craft `rot` = **x,y,z,w**. Missing pos/rot → origin / identity.
- CoM: mass-weighted positive catalogue masses; else average positions; else origin.
- `useAssemblyCom: false` default preserves prior spawn behaviour.
- Wet mass: skip unknown resource names (list them); dry still from parts.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install.

**Counts:** data 65 + sim 137 = **202**.

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Joint flex / snap rules | docs/01 §9 | Out of scope. |
| Stock mass/density units | — | Sum as written. |

## 4. Skipped

- Stretch A (link-order poses)  
- Stretch B (CLI histogram)  
- Stretch C (Hohmann after CoM spawn)  

Primary acceptance only.
