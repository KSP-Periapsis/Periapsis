# STATUS — implementer report

**Brief:** `NEXT.md` (minimal config patch engine)  
**Date:** 2026-08-09  
**Prior:** localization dictionary accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 83 data + 161 sim green.  
**Next brief:** unpaused — mesh/material extract + headless session (`NEXT.md`).

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `data/Patch/ConfigTreeClone.cs` | deep copy |
| `data/Patch/PatchDocument.cs` | parse `@PATCH` / `EDIT` |
| `data/Patch/PatchEngine.cs` | Apply set/insertPair/deletePair/deleteNode |
| `tests/.../PatchEngineTests.cs` | ops, immutability, warnings, sequential |

### Changed

| Path | Change |
|---|---|
| `data/README.md` | patch syntax |
| `README.md` | status row |

### Policies

- Periapsis-owned syntax; **not** ModuleManager.
- Depth-first select by node name + optional where pair.
- `set` replaces all values of key with one pair (or adds).
- Zero matches → warning list; no throw.
- Deep copy; base tree never mutated.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install.

**Counts:** data 83 + sim 161 = **244** (prior 76 data + 7 patch tests).

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Full MM dialect | docs/12 | Explicitly out of scope. |
| Patch ordering graph | docs/12 | List order only. |

## 4. Skipped

- Stretch A (multiply)  
- Stretch B (CLI loc)  
- Stretch C (needsMod)  

Primary acceptance only.
