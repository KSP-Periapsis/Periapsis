# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** mesh/material extract + headless session — **accepted** (`STATUS.md`; 86 data + 162 sim green; Headless runs).

**Unity:** still deferred. Keep shaving pre-Unity gaps.

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths; `--root` only for install-based CLI modes.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. Demo body numbers are **Periapsis content**, not claimed stock ephemerides.
7. Keep **all existing tests green**.
8. Prefer small commits. No Unity.

---

## Gaps this brief targets

| Gap | Deliverable |
|---|---|
| No first-party body content | `content/` demo bodies (+ optional craft) |
| Mesh extract not corpus-wired | Validate `--mode mu-mesh` |
| Mesh DTOs hard to inspect | Wavefront **OBJ** export (engine-neutral) |
| Headless only hardcodes body | Headless loads demo content by default |

---

## Already done (reuse)

| Area | Location |
|---|---|
| `MuMeshExtractor` / DTOs | `data/Model/` |
| `BodyCatalogueConfig` | `sim/Config/` |
| Headless | `tools/Headless` |
| Validate | `tools/Validate` |

---

## Primary task A — demo content pack **[required]**

Create `content/` in the repo (committed text only):

```text
content/
  demo-bodies.cfg      # BODY nodes (existing schema)
  README.md            # what the numbers mean (synthetic demo system)
```

Requirements:

1. At least **two** bodies: a root (e.g. star or primary) and one child with SOI + optional atmosphere params.  
2. Values may be Earth-like / toy scale — label clearly as **demo**, not stock.  
3. Headless defaults: load `content/demo-bodies.cfg` (path relative to cwd or app base — try several, document). Flags can override.  
4. Unit test: catalogue loads from the committed file and `SelectDominant` works for a point inside the child’s SOI.

Optional third body (moon) if easy.

---

## Primary task B — OBJ export **[required]**

```text
MeshObjExport.Write(MeshData mesh, TextWriter) 
// or Write(ModelExtract, directory) producing one .obj per mesh / combined
```

- Positions required; emit `v`.  
- Normals → `vn` if present.  
- Uv0 → `vt` if present.  
- Faces from submesh indices (OBJ is 1-based; document).  
- No materials file required (optional stub `mtllib` skip).

**Tests:** construct tiny `MeshData` (e.g. one triangle) → OBJ string contains `v` and `f` lines; re-parse counts match.

CLI convenience (Validate or Headless subcommand is fine):

```text
dotnet run --project tools/Validate -- --mode mu-obj --mu path/to/file.mu --out dir/
```

If `--mu` file missing in CI, unit tests alone satisfy export; CLI still implemented.

---

## Primary task C — Validate `--mode mu-mesh` **[required]**

```text
--root <install> --mode mu-mesh
```

- Walk `GameData/**/*.mu`.  
- Run extract; count success / fail.  
- Print total meshes, total vertices (sum).  
- Exit 0 if fail == 0 **or** failures ⊆ same residual allowlist as `--mode mu` (document).  
- Must not break existing `--mode mu`.

**Automated test without install:** temp dir with zero mus → 0/0 pass; or skip corpus assert in unit tests and document manual command.

---

## Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 5 --dt 1
# should still work; preferably using content/demo-bodies.cfg
```

Update root `README.md` with content path + mu-mesh + obj commands.

---

## Stretch (at most one)

**A.** Combined OBJ for whole model with object name groups (`o name`).  
**B.** `content/demo-craft.craft` minimal + Headless can spawn it.  
**C.** Bone weights into MeshData + note in OBJ skip.

---

## Out of scope

- Unity / glTF / shaders  
- Stock body extraction from game assets  
- Multibody joints  
- flowMode  
- Residual `.mu` hex archaeology  

---

## When finished

Update **`STATUS.md`**. Stop for a new `NEXT.md`.

---

## Human hand-off

```text
Working directory: Periapsis repo root
Instruction: Follow NEXT.md only.
git log -1 --oneline
```
