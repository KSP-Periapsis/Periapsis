# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** ORBIT bridge + rails step — **accepted** (`STATUS.md`; 32 sim + 44 data tests green).

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths; no game assets in git.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. No inventing stock body constants or open/`[H]` stock behaviour.
7. Keep **all existing tests green**.
8. Prefer small commits.

---

## Already done (do not re-do)

| Area | Location |
|---|---|
| Ellipse / hyperbola two-body | `sim/Orbit/` |
| SOI select / transition | `sim/Bodies/` |
| `ORBIT` config map | `sim/Config/OrbitConfigMap.cs` |
| Single `RailsStep` | `sim/Vessel/RailsPropagator.cs` |
| Data loaders | `data/` |

Skim `sim/README.md` and current `RailsPropagator` / `RailsVessel` APIs first.

---

## Primary task — multi-step rails + impulsive Δv

### Read

1. `docs/09-simulation-core.md` §2.4 (rails vs physics — still **rails only**), §2.10 (impulsive Δv / manoeuvre sketch)
2. Existing vessel/rails types you already have

### 1) Multi-step rails propagation **[required]**

Add a helper (name yours), e.g.:

```text
PropagateRails(vessel, bodies, bodyPositions, tEnd, maxStep) → vessel'
```

or equivalently `(t0, t1, maxStep)` using vessel UT.

Rules:

- Advance from current vessel UT to `tEnd` using steps of size at most `maxStep` (last step may be shorter).
- Each sub-step uses the same semantics as today’s single step: two-body propagate about dominant → SOI reselect → re-elementise if needed.
- `bodyPositions` may be a fixed map (as in current tests) or a callback `Func<double, …>` if easy; **fixed positions are enough** if documented.
- Reject non-positive `maxStep` / `tEnd < UT` with a clear error (or no-op policy — document + test).

**Tests:**

1. Many small steps over ¼ period ≈ one large step (positions agree within a modest tolerance; SOI id same).  
2. Crossing into a child SOI still works when the crossing falls mid-interval (maxStep small enough to resolve).  
3. Zero total duration leaves state unchanged.

### 2) Impulsive Δv **[required]**

Per `docs/09` §2.10:

```text
ApplyImpulsiveDeltaV(vessel, bodies, bodyPositions, deltaV_inertial) → vessel'
```

Behaviour:

1. Obtain inertial state about current dominant (and body frame as you already do).  
2. \(v^+ = v^- + \Delta v\), \(r^+ = r^-\).  
3. Re-elementise about current dominant μ.  
4. Optionally re-run SOI select (should usually be unchanged if Δv is pure velocity).  
5. UT unchanged unless you document otherwise (prefer **unchanged**).

**Tests (synthetic):**

1. Circular orbit + prograde Δv → new \(a\) larger; still ellipse (for moderate burn).  
2. Retrograde Δv sufficient to produce \(e\) increase or lower periapsis — assert a clear inequality.  
3. Round-trip: Δv then −Δv returns near original elements (within tolerance).  
4. State position continuous (identical \(r\)) across the burn.

Coordinate frame for Δv: **same inertial frame** as SOI/rails (document in `sim/README.md`). Do not invent vessel-local burn axes unless you also implement attitude (out of scope).

### 3) Situation label (lightweight) **[required]**

Add a pure function classifying orbit **about the current dominant body** into a small enum, e.g.:

| Label | Rule (document exactly what you implement) |
|---|---|
| BoundEllipse | \(e < 1\), \(a > 0\), periapsis radius \(> R_{\mathrm{body}}\) if you have radius; else skip surface check |
| Escaping | \(e \ge 1\) or hyperbolic \(a < 0\) |
| Suborbital | bound but apoapsis radius \(\le R_{\mathrm{body}} + h_{\mathrm{atm}}\) **only if** you add optional atmosphere height on `BodyRecord`; otherwise **omit** this label |
| Unknown / Other | fallback |

Minimum acceptable: **BoundEllipse** vs **Escaping** from elements + μ only, with tests.  
If you extend `BodyRecord` with optional `Radius` / `AtmosphereHeight`, keep them **synthetic** in tests; do not load stock.

Map to save tokens later is **not** required (`ORBITING` / `ESCAPING` string names may be used as enum names only if you treat them as data-contract-ish labels — prefer neutral names like `Bound` / `Escape` to avoid trademark noise).

### Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

All prior tests + new multi-step + Δv (+ situation) tests green. No install.

---

## Stretch (at most one)

**A.** Burn in a simple local frame: given a basis from \(r, v\) (prograde = \(\hat v\), normal = \(\widehat{r\times v}\), radial = \(\hat v \times\) normal), accept Δv components and convert to inertial.  

**B.** Sibling moon: two children; deepest SOI wins.  

**C.** Serialize vessel back to a minimal `ORBIT` node after propagate/burn (reuse `OrbitConfigMap`).

---

## Out of scope

- Continuous thrust / physics integration  
- Atmosphere, aero, drag  
- Stock body tables  
- Unity  
- Full manoeuvre-node UI / planner  
- Staging, resources  
- Residual `.mu`  

---

## When finished

Update **`STATUS.md`**: paths, test command, doc gaps, skipped work. Stop for a new `NEXT.md`.

---

## Human hand-off

```text
Working directory: Periapsis repo root
Instruction: Follow NEXT.md only.
```
