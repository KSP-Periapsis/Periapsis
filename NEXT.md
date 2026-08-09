# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** PART catalogue + craft dry mass + CLI — **accepted** (`STATUS.md`; 60 data + 124 sim green).

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths (tests use fixtures / synthetic bodies).
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. Keep **all existing tests green**.
7. Prefer small commits.
8. Spawn is a **smoke bridge** data→sim, not full multi-body craft physics.

---

## Already done

| Area | Notes |
|---|---|
| CraftDocument / mass estimate / PART catalogue | `data/Craft`, `data/Parts` |
| RailsVessel, circular orbit helpers | `sim/` |
| Validate craft/parts modes | `tools/Validate` |

---

## Primary task — attachment nodes + craft orbit spawn

### Read

1. `docs/01` §7.1 (`node_stack_*`, `node_attach` — 6–7 comma-separated numbers)  
2. Existing `PartDefinition`, `CraftDocument`, `RailsVessel` / `TwoBody`  

### 1) Attachment node parse **[required]**

From a `PART` definition (pairs with keys starting `node_stack_` or key `node_attach`):

```text
AttachmentNode
  Key          // e.g. node_stack_top or node_attach
  Position     // first 3 numbers (part-local)
  Direction    // next 3 numbers
  SizeClass    // optional 7th number as int
```

```text
PartDefinition.GetAttachmentNodes() → IReadOnlyList<AttachmentNode>
// or free function ParseAttachmentNodes(PartDefinition)
```

**Tests:**

1. `node_stack_top = 0, 1, 0, 0, 1, 0, 1` → position/dir/size.  
2. Six-field form (no size) works.  
3. Whitespace after commas tolerated.  
4. Non-node keys ignored.

### 2) Craft → single-body circular spawn **[required]**

Treat the whole craft as **one point mass** on rails (no joint graph):

```text
CraftSpawn.ToCircularOrbit(
  craft,
  partCatalogue,
  body,           // BodyRecord with μ (and optional R)
  altitude,       // circular altitude above R if R set, else interpret as radius-from-centre policy — document
  ut
) → RailsVessel
```

Rules:

- `EstimateDryMass`; if any parts missing from catalogue, **fail** with missing names (or allow partial with flag — default fail).  
- Mass is recorded if you extend vessel/inventory; minimum: vessel can fly with default mass 1 if you only need orbit geometry — **prefer** setting dry mass on a small inventory or documenting that mass is unused for pure rails.  
- Build circular elements about `body` at radius \(R + h\) (require body radius for altitude API) or absolute radius if you expose `ToCircularOrbitRadius`.  
- Dominant body id = body.Id.  
- UT set.

**Tests (synthetic body + fixture craft + catalogue):**

1. One-part craft → circular orbit: \(e \approx 0\), \(a \approx R+h\).  
2. Two-part craft mass sum used if you attach inventory; at least part count ≥ 1 and orbit valid.  
3. Missing catalogue entry → clear failure.  
4. Situation BoundEllipse (or equivalent).

Placement of API: `sim/Craft/` or `sim/Vessel/CraftSpawn.cs` with reference to `data` (already exists).

### 3) Docs

- `data/README.md`: attachment node support.  
- `sim/README.md`: craft spawn = point-mass rails only.

### Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install required.

---

## Stretch (at most one)

**A.** Include propellant mass from craft `RESOURCE` children using densities from a small resource catalogue fixture.  
**B.** CLI: craft mode reports vessels whose parts are all in a prebuilt parts catalogue loaded from `--root` GameData (may be slow; optional).  
**C.** Spawn then one Hohmann raise as smoke (reuse planner).

---

## Out of scope

- Multi-body structural craft / joints  
- Attachment compatibility rules (`docs/01` §9)  
- Editor UI  
- Stock body μ from install  
- Unity  
- Residual `.mu`  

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
