# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** attachment nodes + craft orbit spawn — **accepted** (`STATUS.md`; 64 data + 128 sim green).

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. Keep **all existing tests green**.
7. Prefer small commits.
8. Still **no** multibody joint solver — rigid assembly bookkeeping only.

---

## Already done

| Area | Notes |
|---|---|
| CraftDocument, PART catalogue, mass estimate | `data/` |
| Attachment nodes | `AttachmentNode` |
| Point-mass `CraftSpawn.ToCircularOrbit` | `sim/Vessel/CraftSpawn.cs` |
| Full orbital/physics stack | `sim/` |

---

## Primary task — craft assembly poses + centre of mass

### Read

1. `docs/01` §12.6 (craft PART `pos` / `rot` / `link`)  
2. Existing `CraftPart`, `CraftDocument`, `CraftSpawn`, `Vec3` (and add quaternion type if missing)

### 1) Quaternion / pose math **[required]**

If not already present, add minimal double-precision:

```text
Quat  // unit quaternion, rotate vector, multiply, from craft `rot = x,y,z,w` (document component order — stock craft uses x,y,z,w as in docs samples)
Pose  // position + rotation
```

**Tests:** identity; 90° about axis; compose two poses; parse `0,0,0,1` as identity-like.

### 2) Assembly from craft **[required]**

Build a rigid snapshot of all parts in a **root-relative** frame:

```text
CraftAssembly.Build(craft, catalogue?) → 
  RootIndex
  Parts: { PartInstanceId, PartName, LocalPose (from craft pos/rot), Mass? }[]
  CentreOfMass  // mass-weighted using catalogue dry mass; skip zero/unknown mass with documented policy
```

Rules:

- Use each part’s `pos` / `rot` as stored in the craft file (editor/assembly space).  
- If `pos`/`rot` missing, use origin / identity.  
- `CentreOfMass`: among parts with known positive mass from catalogue; if none known, CoM = origin or average of positions — **document**.  
- Links: optional connectivity check (warn if link token does not match any part id) — nice for tests, not required to fail build.

**Tests:**

1. Single part at origin → CoM origin.  
2. Two equal masses at known offsets → CoM midpoint.  
3. Unequal masses → CoM closer to heavier.  
4. Rotated part: pose retained (rotation not identity when rot set).

### 3) Spawn using CoM frame **[required]**

Extend spawn (or add overload):

```text
CraftSpawn.ToCircularOrbit(..., useAssemblyCom: true)
```

- Build assembly; place **CoM** on the circular orbit (not necessarily root part origin).  
- Point-mass rails vessel as today (still one body).  
- Preserve existing API behaviour when flag false / default documented.

**Tests:** two-part craft with offset masses; vessel orbit radius still \(R+h\); does not throw.

### 4) Optional propellant mass on estimate **[required light]**

Extend dry-mass helper or add:

```text
EstimateWetMass(craft, partCatalogue, resourceCatalogue) 
```

- Sum dry mass + for each PART child node `RESOURCE` with `name` + `amount` (and optional `maxAmount`), add \(\rho \times amount\) when density known.  
- Missing resource def → skip with list of missing names (like parts).

**Tests:** fixture with one RESOURCE and known density → wet > dry.

### Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install. Update `data/README.md` + `sim/README.md` briefly.

---

## Stretch (at most one)

**A.** World poses: if a part has no pos, leave at origin (already); or attempt root-relative from link order — only if simple.  
**B.** CLI craft mode reports average parts-per-craft histogram.  
**C.** After CoM spawn, run one Hohmann raise smoke.

---

## Out of scope

- Joint flex / physics per part  
- Attachment snap / size-class rules  
- Unity rendering of hierarchy  
- Stock body catalogue  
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
