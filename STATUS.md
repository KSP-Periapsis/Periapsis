# STATUS — implementer report

**Brief:** `NEXT.md` (attachment nodes + craft orbit spawn)  
**Date:** 2026-08-09  
**Prior:** PART catalogue + craft dry mass + CLI accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 64 data + 128 sim green; next brief is craft assembly poses + CoM.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `data/Parts/AttachmentNode.cs` | node_stack_* / node_attach parse |
| `sim/Vessel/CraftSpawn.cs` | craft → circular point-mass RailsVessel |
| `tests/.../AttachmentNodeTests.cs` | 6/7-field, whitespace, ignore non-nodes |
| `tests/.../CraftSpawnTests.cs` | circular spawn, mass, missing fail |

### Changed

| Path | Change |
|---|---|
| `data/Parts/PartDefinition.cs` | `GetAttachmentNodes()` |
| `data/README.md` | attachment node note |
| `sim/README.md` | craft spawn = point mass only |
| `README.md` | status row |

### Policies

- Attachment: first 3 = position, next 3 = direction, optional 7th = size class.
- Spawn fails on missing catalogue names (default).
- `ToCircularOrbit` requires body equatorial radius; `ToCircularOrbitRadius` for absolute \(a\).
- Mass stored on inventory; pure rails does not use mass for motion.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install.

**Counts:** data 64 + sim 128 = **192** (prior 60+124; +4 attachment, +4 spawn).

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Attachment compatibility | docs/01 §9 | Out of scope. |
| Multi-body craft joints | — | Out of scope. |

## 4. Skipped

- Stretch A (resource propellant on spawn)  
- Stretch B (CLI catalogue coverage)  
- Stretch C (Hohmann after spawn)  

Primary acceptance only.
