# STATUS — implementer report

**Brief:** `NEXT.md` (mesh/material extract + headless session)  
**Date:** 2026-08-09  
**Prior:** minimal config patch engine accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 86 data + 162 sim green; Headless OK; next brief is demo content + OBJ + mu-mesh CLI.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `data/Model/ModelExtract.cs` | MeshData, MaterialData, ModelExtract DTOs |
| `data/Model/MuMeshExtractor.cs` | extract meshes/materials/textures from .mu |
| `tools/Headless/` | console rails session host |
| `tests/.../MuMeshExtractorTests.cs` | payload fixture + texture resolve |
| `tests/.../HeadlessSessionTests.cs` | 10-step world smoke |

### Changed

| Path | Change |
|---|---|
| `Periapsis.sln` | Headless project |
| `data/README.md` | mesh extract |
| `README.md` | Headless command + status |

### Policies

- Neutral DTOs only (no Unity Mesh/Material).
- Mesh: positions + indices required; normals/UVs/tangents when present.
- Sub-tag 20 bone weights skipped (not stored).
- Headless: synthetic body R=6e6, circular 200 km, `World.AdvanceRails`.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 10 --dt 1
```

Optional corpus (manual, not added as Validate mode this brief):

```powershell
# Structural byte-exact still:
dotnet run --project tools/Validate -- --root "<install>" --mode mu --allow-residual
```

**Counts:** data 86 + sim 162 = **248**.

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Full bone-weight export | docs/02 §8.2.2 | Skipped (stretch C). |
| Unity mesh upload | docs/10 | Deferred. |

## 4. Skipped

- Stretch A (Validate `--mode mu-mesh` corpus)  
- Stretch B (demo-bodies.cfg)  
- Stretch C (bone weights in MeshData)  

Primary acceptance only.
