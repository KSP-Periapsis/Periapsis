# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session; you only need this file + `docs/` + existing code.  
**Previous brief:** sim skeleton (frames + elliptical two-body) — **accepted** (`STATUS.md`, tests green).

---

## Hard constraints

1. Work **only** inside this repository root. Do not browse parent directories.
2. Use only: existing `data/`, `sim/`, `tools/`, `tests/`, `docs/`, this `NEXT.md`, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources. If unsure whether a path is allowed: **it is not.**
4. No hardcoded install paths. No game assets in git.
5. Naming: `docs/06-terminology.md` + `docs/CONTRIBUTING.md` (no original-game marks in new identifiers/prose).
6. Where docs say open / `[H]` / needs observation: **do not invent stock numbers or stock behaviour.** Synthetic bodies only.
7. Extend `sim/`; do not rewrite the data layer unless you hit a real bug.
8. Prefer small commits on `main` or a short-lived branch.

---

## Already done (do not re-do)

| Area | Notes |
|---|---|
| `data/` | Config, textures, `.mu` (701/702) |
| `sim/` | Vec3, camera projection, elliptical state↔elements, Kepler propagate |
| Tests | Data + 12 sim tests — must stay green |

Read `sim/README.md` and skim `sim/Orbit/*` before adding APIs so you match existing conventions (internal radians; save-boundary ° helpers).

---

## Primary task — hyperbola + synthetic SOI domain

### Read

1. `docs/09-simulation-core.md` §2.2 (two-body, including hyperbolic guards), §2.3 (patched conics / SOI state machine), §1.2 (body schema fields you need: \(\mu\), \(R_{\mathrm{SOI}}\), parent id — **not** stock values)
2. `docs/07` ADR-001 / ADR-002 (sim stays engine-free)

### 1) Hyperbolic two-body **[required]**

Extend `sim/Orbit` (or clear sibling types) so that for \(e > 1\) and \(a < 0\) (or your consistent hyperbolic convention):

- State \((r,v)\) → elements  
- Elements → state at a given true/mean anomaly (or equivalent)  
- Propagate forward in time along the hyperbola (universal variable or hyperbolic anomaly — your choice if tests pass)

**Tests (synthetic \(\mu\)):**

- Round-trip state → elements → state within a tight tolerance for a clear hyperbolic flyby geometry  
- \(v_\infty\) / energy consistent with \(a < 0\) (see `docs/09` §2.2 table)  
- Propagation: position moves outward after periapsis on an escape branch  

Elliptical tests must still pass.

### 2) Synthetic body catalogue + SOI domain **[required]**

Implement a **minimal** in-memory body record (not loaded from install):

| Field | Role |
|---|---|
| Id | int or string |
| \(\mu\) | m³/s² |
| \(R_{\mathrm{SOI}}\) | m (sphere of influence radius) |
| ParentId | optional (null/none for system root) |

Provide a tiny **synthetic hierarchy** in tests only, e.g.:

- Body **P** (parent): large SOI, given \(\mu_P\)  
- Body **C** (child of P): smaller SOI, \(\mu_C\), centre moving on a simple prescribed orbit **or** fixed offset in parent-inertial for the test (document which)

You do **not** need a full ephemeris. For the handoff test it is enough that:

- You can express vessel position in a shared **star-inertial** (or parent-inertial) frame  
- You can evaluate \(\|r - r_C\|\) vs \(R_{\mathrm{SOI},C}\)

### 3) Domain state machine **[required]**

Per `docs/09` §2.3:

- At most one **dominant** body at a time  
- Enter child SOI when inside \(R_{\mathrm{SOI}}\) of the child (and child is the deepest such body)  
- Exit child when outside its SOI  
- On transition: **position and velocity continuous** in the shared inertial frame; only the dominant-body id / element set rewrite  

API sketch (names yours):

```text
DominantBodyId SelectDominant(bodies, vesselPositionInertial, bodyPositionsInertial)
OnTransition: re-elementise about new μ if you expose elements; state vector unchanged in inertial frame
```

**Tests:**

1. Vessel far from C → dominant = P  
2. Vessel moved inside C’s SOI → dominant = C  
3. Vessel moved back out → dominant = P  
4. Across a transition, inertial \(r,v\) are unchanged (bit-identical or exact equality)  
5. Optional: re-derived elements about the new body are finite and usable (ellipse or hyperbola as geometry dictates)

**Out of scope for SOI this brief:** hysteresis (docs mark `[H]`), multi-moon deep trees beyond one parent+one child, stock body indices.

### 4) Wiring

- Keep **zero** engine references in `sim/`  
- Prefer **no** new `data/` dependency unless stretch B  
- Update `sim/README.md` with hyperbolic + SOI notes  
- All tests: `dotnet test Periapsis.sln` green  

### Acceptance (primary)

```powershell
cd Periapsis   # repo root
dotnet test Periapsis.sln
```

- Prior data + ellipse tests pass  
- New hyperbola + SOI tests pass  
- No install path required  

---

## Stretch (optional — at most one, only if primary is green)

**A.** Second child body (sibling moons): deepest-SOI wins when nested/overlapping per a documented rule.  

**B.** Map eight `ORBIT` keys from an in-memory config tree (`data` config types) into `OrbitalElements` with correct units; unit test from a string snippet only.  

**C.** Simple “rails step”: given dominant body + elements + Δt, propagate and re-run SOI select once (no full mission loop).

---

## Explicitly out of scope

- Stock \(\mu / R / R_{\mathrm{SOI}}\) from the real game  
- Atmosphere, aero, thermal, resources, staging  
- Unity / rendering  
- Full time-warp UI modes  
- Closing the residual `.mu` file  
- Observation queue  

---

## When finished

Update **`STATUS.md`** with:

1. Paths added/changed  
2. How to test  
3. Doc gaps (section refs into `docs/` only)  
4. What you skipped  

Do not start a new roadmap without a replacement `NEXT.md` from the orchestrator.

---

## Human hand-off

```text
Working directory: Periapsis repository root
Instruction: Follow NEXT.md only.
```
