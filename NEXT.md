# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** hyperbola + synthetic SOI — **accepted** (`STATUS.md`; `dotnet test` 21 sim + 44 data green).

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths; no game assets in git.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. No inventing stock body constants or stock gameplay behaviour marked open/`[H]` in docs.
7. Keep **all existing tests green**. Extend `sim/` (and `data/` only where this brief requires).
8. Prefer small commits.

---

## Already done (do not re-do)

| Area | Notes |
|---|---|
| Config parse/write | `data/Config/` |
| Textures + `.mu` | `data/Texture/`, `data/Model/` |
| Ellipse + hyperbola two-body | `sim/Orbit/TwoBody.cs` |
| Synthetic SOI select / transition | `sim/Bodies/` |
| Camera projection | `sim/Frames/` |

Skim `sim/README.md` and `STATUS.md` before coding.

---

## Primary task — ORBIT bridge + rails step

Connect **save-shaped orbit text** to **sim propagation**, then take one (or many) **on-rails** steps with SOI re-selection.

### Read

1. `docs/09-simulation-core.md` §1.3 (`ORBIT` eight fields + units), §2.3 (SOI), §2.4 (rails vs physics — implement **rails only**)
2. `docs/01-config-container-format.md` §12.5 (`ORBIT` emission order) and whatever you need of §2–§3 for parsing a snippet
3. Existing `data/Config/*` API (reuse; do not fork a second parser)

### 1) `ORBIT` DTO map **[required]**

From an in-memory config tree (parsed with `Periapsis.Data.Config`):

- Locate a child node named `ORBIT` (or parse a standalone snippet whose root elements include `ORBIT { … }`).
- Read keys: `SMA`, `ECC`, `INC`, `LPE`, `LAN`, `MNA`, `EPH`, `REF` (`docs/09` §1.3 / `docs/01` §12.5).
- Map into existing `OrbitalElements` (or a thin wrapper) with **correct units**:
  - `INC`, `LPE`, `LAN` → **degrees** on the wire → convert to internal radians if that is still the sim convention
  - `MNA` → **radians** on the wire
  - `SMA` metres, `ECC` dimensionless, `EPH` seconds, `REF` body id

Also provide the reverse: elements → ordered pairs/node suitable for writing with `ConfigWriter` (field order as §12.5).

**Tests:** hand-written string snippets only (no install). Round-trip parse → elements → write → parse ≈ equal (angles within a tight tolerance).

### 2) Vessel rails state **[required]**

Minimal vessel (names yours):

| Field | Role |
|---|---|
| Dominant body id | matches `REF` / SOI result |
| Elements about dominant body | or state vector + ability to re-elementise |
| Optional display name | ignore for physics |

Factory: build vessel from `ORBIT` node + a **synthetic** `BodyRecord` catalogue (test-provided μ; `REF` indexes your synthetic list, **not** stock).

### 3) On-rails step **[required]**

```text
RailsStep(vessel, bodies, bodyPositions, Δt) → vessel'
```

Behaviour:

1. Propagate two-body about **current** dominant μ for duration `Δt` (`docs/09` §2.4 rails).  
2. Obtain inertial state (use same frame conventions as SOI tests — document in `sim/README.md`).  
3. `SelectDominant` with current body positions.  
4. If dominant changed: `TransitionToBody` / re-elementise; inertial \(r,v\) continuous.  
5. Return updated vessel (elements and/or state + new dominant id).

**Tests (synthetic):**

1. Ellipse on parent: step ¼ period → radius still ~a (or match your geometry).  
2. Vessel starts outside child SOI, after steps (or one large step) geometry places it inside → dominant becomes child; inertial state continuous across the step that crosses.  
3. Hyperbola about parent still propagates under rails step (smoke).  
4. All prior tests green.

You may keep child body **fixed** in inertial space for tests (as in the previous SOI fixture), or move it slowly; document the choice.

### 4) Wiring

- `sim` may reference `data` **for this brief** (config types only). Do not reference engines.
- If project reference `sim` → `data` is added, keep layering documented in `sim/README.md` (sim still has no Unity).
- Alternatively: put the ORBIT mapper in a small `data` or `sim` adapter project — prefer **simplest**: mapper in `sim` with project reference to `data`, or mapper in `data` that returns POCOs consumed by sim. Pick one; avoid circular references.

### Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install required. Primary features covered by new tests.

---

## Stretch (at most one, only if primary green)

**A.** Multi-step rails loop helper: `PropagateRails(vessel, bodies, positions, t0, t1, maxStep)` with simple max step size.  

**B.** Second moon sibling: deepest SOI wins (document rule).  

**C.** Impulsive Δv: apply Δv in inertial frame at a UT, re-elementise (`docs/09` §2.10 sketch).

---

## Out of scope

- Stock body catalogue / reading μ from install  
- Physics integration (forces, joints, aero)  
- Atmosphere, resources, staging  
- Unity  
- Time-warp UI factors  
- Fixing residual `.mu`  
- Full career `GAME` save load  

---

## When finished

Update **`STATUS.md`**: paths, how to test, doc gaps (`docs/` refs only), skipped work.  
Stop until a new `NEXT.md` appears.

---

## Human hand-off

```text
Working directory: Periapsis repo root
Instruction: Follow NEXT.md only.
```
