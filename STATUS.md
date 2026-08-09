# STATUS — implementer report

**Brief:** `NEXT.md` (demo content + OBJ + mu-mesh CLI)  
**Date:** 2026-08-09  
**Prior:** mesh extract + headless accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 90 data + 163 sim green; next brief is demo craft + minimal flowMode.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `content/demo-bodies.cfg` | synthetic BODY pack (root + planet + moon) |
| `content/README.md` | demo content notes |
| `data/Model/MeshObjExport.cs` | Wavefront OBJ writer (1-based faces) |
| `tests/.../MeshObjExportTests.cs` | triangle v/f counts |
| `tests/.../DemoBodiesTests.cs` | load + SelectDominant |
| `tests/.../MuMeshModeSmokeTests.cs` | empty GD; OBJ write |

### Changed

| Path | Change |
|---|---|
| `tools/Headless/Program.cs` | load demo-bodies.cfg; `--bodies` / `--body` |
| `tools/Validate/Program.cs` | `--mode mu-mesh`, `--mode mu-obj` |
| `README.md` | content + commands |

### Policies

- Demo numbers are **not** stock.
- OBJ faces 1-based; optional vn/vt.
- `mu-mesh` failures may use same residual allowlist as `mu` with `--allow-residual`.
- Headless path search: cwd, assembly dir, walk-up, then hardcoded fallback if file missing.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 5 --dt 1
```

Install (optional):

```powershell
dotnet run --project tools/Validate -- --root "<install>" --mode mu-mesh --allow-residual
dotnet run --project tools/Validate -- --mode mu-obj --mu "<file.mu>" --out "out/obj"
```

**Counts:** data 90 + sim 163 = **253**.

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Stock body µ | docs/09 Q1 | Still open; demo only. |
| glTF / Unity | — | Deferred. |

## 4. Skipped

- Stretch A (combined multi-object OBJ groups)  
- Stretch B (demo-craft.craft)  
- Stretch C (bone weights)  

Primary acceptance only.
