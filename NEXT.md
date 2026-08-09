# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** staging + multi-tank drain + ascent smoke — **accepted** (`STATUS.md`; 98 sim + 44 data green).

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths in code. Optional `--root` **only** for stretch B.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`. Data literals in config schemas are fine as keys you define (prefer neutral keys like `mu`, `radius`, `soi`).
6. Do **not** embed stock body numbers as “the truth.” Fixtures may use any synthetic values. If you load stock resource **names/densities** from install (stretch only), treat them as data, not as proven physics.
7. Keep **all existing tests green**.
8. Prefer small commits.

---

## Already done (do not re-do)

Large sim surface including ascent smoke. This brief is **data↔sim catalogue wiring** + one orbital timing utility — not new aero/rails physics.

Reuse: `data/Config`, `BodyRecord`, `ResourceDefinition`, `Orbit` math.

---

## Primary task — config catalogues + time to true anomaly

### Read

1. `docs/09-simulation-core.md` §1.2 (body fields needed), §1.6 (resource definition fields — name + density minimum)
2. `docs/01` config tree model (nodes/pairs)
3. Existing `OrbitConfigMap` as a pattern for config ↔ sim mapping

### 1) Resource definition from config **[required]**

Support loading from a **string snippet** (no install):

```text
RESOURCE_DEFINITION
{
	name = TestPropellant
	density = 0.005
}
```

(Keys as above; ignore unknown pairs. Density is mass per resource unit in **your SI convention** already used in sim — document.)

API e.g. `ResourceDefinitionConfig.Parse(tree or text) → ResourceDefinition`  
Multiple definitions in one file → list.

**Tests:** parse one/two defs; density/name; reject missing name.

### 2) Body catalogue from config **[required]**

Define a **Periapsis-owned** schema (not claimed as stock file format), e.g.:

```text
BODY
{
	id = 1
	mu = 3.986004418e14
	radius = 6371000
	soi = 1e9
	parent = 0
	atmRho0 = 1.225
	atmScaleHeight = 8500
	atmTop = 120000
}
```

Rules:

- `parent = 0` or absent → no parent (root).  
- Atmosphere fields optional; if present, can build `ExponentialAtmosphere`.  
- `soi` → `R_SOI`.  
- Multiple `BODY` nodes → catalogue `IReadOnlyDictionary<int, BodyRecord>` (and optional atmosphere map).

**Tests:** two-body hierarchy snippet; lookup by id; atmosphere parameters round-trip into exponential model sample at h=0.

### 3) Time to true anomaly **[required]**

On an **elliptical** orbit about μ:

```text
TimeToTrueAnomaly(elements, μ, nuTarget) → Δt ≥ 0
```

- Propagate along the current branch to the next occurrence of true anomaly `nuTarget` (radians internal).  
- Document multi-rev policy: **next future time only** (0 ≤ Δt < period for ellipses when already at target → 0 or full period — pick one and test).

**Tests:**

1. Circular: time between two anomalies = \(\Delta\nu / n\).  
2. Eccentric ellipse: from periapsis (\(\nu=0\)) to \(\nu=\pi\) ≈ half period.  
3. Consistency: propagate by returned Δt → true anomaly ≈ target.

### 4) Small integration **[required]**

One test that:

1. Loads bodies + resource def from config **strings**.  
2. Builds inventory/thruster or rails vessel from those defs.  
3. Uses time-to-true-anomaly **or** catalogue bodies in a short rails/physics smoke (need not be full ascent again).

### Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install for primary. Update `sim/README.md` (and `data/` notes if parsers live there) with schema keys.

**Layering:** parsers may live in `data/` or `sim/Config/`; avoid circular project refs. Prefer:

- `data` stays free of sim maths  
- `sim` may reference `data` (already does) for config trees  

---

## Stretch (at most one)

**A.** Tabular atmosphere from config list of `key = h rho` style pairs.  

**B.** Optional CLI: `--root <install> --mode resources` counts `RESOURCE_DEFINITION` nodes under GameData (names+density only); do not fail on unknown keys.  

**C.** Sibling moon deepest-SOI test using catalogue-loaded bodies.

---

## Out of scope

- Stock body μ extraction from Unity assets  
- Full `PART` module simulation  
- `flowMode` graph  
- Unity  
- Patch language  
- Residual `.mu`  

---

## When finished

Update **`STATUS.md`**. Stop for a new `NEXT.md`.

---

## Human hand-off

```text
Working directory: Periapsis repo root
Instruction: Follow NEXT.md only.
git log -1 --oneline   # should mention catalogue / true anomaly brief
```
