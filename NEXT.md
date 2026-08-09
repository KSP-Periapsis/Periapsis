# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** minimal config patch engine — **accepted** (`STATUS.md`; 83 data + 161 sim green).  
**Unity:** still deferred. This brief shaves pre-Unity gaps: **mesh/material extract** + **headless session tick**.

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths. Use `--root` only where noted.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. Keep **all existing tests green**.
7. Prefer small commits.
8. **No Unity / no GPU APIs** — neutral DTOs and console host only.

---

## Gaps this brief targets

| Gap | Deliverable |
|---|---|
| `.mu` → something an engine can consume later | Neutral mesh + material DTOs |
| No single “tick the world” host | Headless session loop in `tools/` |
| (Not this brief) stock body µ, joints, shaders, flowMode | Leave for later |

---

## Already done (reuse)

| Area | Location |
|---|---|
| `.mu` structural reader | `data/Model/MuReader.cs` |
| Texture resolve | `data/Texture/TextureResolver.cs` |
| World / rails / physics | `sim/World`, `sim/Physics`, … |
| Validate CLI | `tools/Validate` |

Read `MuReader` and mesh-related sections of `docs/02` before inventing a second parser. **Prefer extending `MuReader`** (or a thin `MuMeshExtractor` that uses it) over a parallel binary walk.

---

## Primary task A — neutral mesh & material extract **[required]**

### Read

1. `docs/02-mu-model-container.md` §8 (mesh payload, indices, multi-submesh `[19]` repeat, sub-tag 20)  
2. `docs/02` §7 / §9 (materials, shaders, properties)  
3. `docs/03` §3 (texture resolve)

### DTOs (names yours)

```text
MeshData
  Positions: Vec3[] or float[] xyz
  Normals?: float[]
  Tangents?: float[]  // 4-component if present
  Uv0?: float[]       // 2-component
  Uv1?: float[]
  Submeshes: { Indices: int[] }[]   // triangle lists
  // bone weights optional — skip or stub if painful; document

MaterialData
  Name?
  ShaderName?          // string when present (format v4–5)
  Properties: { Name, Kind, Value... }[]  // enough to find _MainTex index
  MainTextureRef?      // raw table string if bound
  MainTexturePath?     // resolved path if --root/dir provided

ModelExtract
  ObjectName
  Local transform if easy (pos/rot/scale from object record)
  Meshes: MeshData[]
  Materials: MaterialData[]
```

### API

```text
MuMeshExtractor.Extract(path or stream) → ModelExtract
// or list of extracts per rendered object with mesh
```

Requirements:

1. At least **positions + indices** for every mesh that `MuReader` already understands.  
2. Pull normals/UVs when sub-arrays exist.  
3. Materials: shader name + property list; if a property is a texture index, copy the texture table string.  
4. Optional helper: `ResolveTextures(extract, modelDirectory)` using `TextureResolver`.  
5. **Do not** create Unity `Mesh` types.

### Tests

1. Synthetic or fixture: if you can build a minimal `.mu` bytes fixture, do; else test extractors’ pure helpers and **one integration test skipped unless file path env set**. Prefer: unit-test index triangulation counts / submesh split with a **hand-built byte buffer** if feasible from `docs/02`.  
2. If hand-built `.mu` is too hard: test `ModelExtract` merge/resolve logic with constructed DTOs + temp texture files for resolve.  
3. Corpus (stretch or manual): document  
   `dotnet run --project tools/Validate -- --root <install> --mode mu-mesh`  
   reporting files extracted / failed (must not regress `--mode mu` byte-exact counts).

Minimum automated bar: **DTO + extract path compiles; resolve helper tested; mu mode still green.**  
Strongly preferred: at least one binary fixture mesh with known vertex/index counts.

---

## Primary task B — headless session host **[required]**

### Goal

A small console app (new project under `tools/Headless` or extend Validate with `--mode session`) that:

1. Builds a **synthetic** body + vessel (circular orbit or craft spawn).  
2. Runs N steps of `World.AdvanceRails` and/or `FlightSession` physics.  
3. Prints a one-line summary per step or every K steps: `UT`, altitude or radius, speed, mode, situation.  
4. Exits 0.

No interactive input required for the happy path (flags for steps, dt).

```text
dotnet run --project tools/Headless -- --steps 100 --dt 1
```

**Tests:** optional; a unit test that runs 10 steps on a world without console is enough smoke.

### Acceptance (both A and B)

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 10 --dt 1
```

(Headless project name as you create it.)

Document commands in root `README.md`.

---

## Stretch (at most one)

**A.** `--mode mu-mesh --root` corpus summary (vertex totals, fail list).  
**B.** Ship a tiny `content/demo-bodies.cfg` using existing `BODY` schema for Headless default.  
**C.** Include bone-weight channels in `MeshData` when sub-tag 20 present.

---

## Out of scope

- Unity project / URP / shaders  
- Stock body µ from game assets  
- Multibody joints  
- flowMode graph  
- Closing residual `decouplerRadialHDM.mu`  
- Patch engine features beyond what exists  

---

## When finished

Update **`STATUS.md`** with paths, how to run Headless + tests, doc gaps.  
Stop for a new `NEXT.md`.

---

## Human hand-off

```text
Working directory: Periapsis repo root
Instruction: Follow NEXT.md only.
git log -1 --oneline   # should mention mesh extract / headless
```
