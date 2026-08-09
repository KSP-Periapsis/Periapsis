# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** multi-step rails + impulsive Δv + situation — **accepted** (`STATUS.md`; 46 sim + 44 data green).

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

| Area | Notes |
|---|---|
| Two-body ellipse/hyperbola, SOI, rails multi-step | `sim/` |
| Inertial impulsive Δv | `RailsPropagator.ApplyImpulsiveDeltaV` |
| `ORBIT` config map | `OrbitConfigMap` |
| Situation BoundEllipse / Escaping | `OrbitSituation` |

Read current `RailsPropagator` / `RailsVessel` APIs and `sim/README.md` first.

---

## Primary task — orbital local frame + manoeuvre node

### Read

1. `docs/09-simulation-core.md` §2.10 (impulsive Δv / manoeuvre sketch)  
2. Existing inertial Δv path (reuse; do not duplicate physics)

### 1) Orbital local basis **[required]**

From inertial state \((r, v)\) about the current attractor, build an orthonormal basis (document handedness in `sim/README.md`):

| Axis | Definition (use this unless you document a clear equivalent) |
|---|---|
| **Prograde** | \(\hat v = v / \|v\|\) |
| **Normal** | \(\widehat{r \times v}\) (orbit plane normal; if near-zero cross product, fail clearly or freeze a conventional basis — test non-degenerate cases) |
| **Radial** | complete the right-handed triad (e.g. \(\hat n \times \hat v\) or \(\hat v \times \hat n\) — **pick one, document, test**) |

Provide:

```text
OrbitalBasis.FromState(r, v) → { Prograde, Normal, Radial }  // unit Vec3 each
ToInertial(dV_prograde, dV_normal, dV_radial) → Vec3 inertial
```

**Tests:** unit lengths ≈ 1; mutual orthogonality; prograde parallel to \(v\); for a circular equatorial-style fixture, normal roughly along \(+\hat z\) if motion is in xy.

### 2) Local-frame impulsive burn **[required]**

```text
ApplyImpulsiveDeltaVLocal(vessel, bodies, bodyPositions, dVp, dVn, dVr) → vessel'
```

- Build basis from pre-burn state.  
- \(\Delta v_{\mathrm{inertial}} =\) linear combination of basis vectors.  
- Delegate to existing inertial burn (or shared core) so behaviour stays one code path.  
- \(r\) continuous; UT unchanged.

**Tests:**

1. Pure prograde local burn matches pure inertial \(\Delta v = |\Delta v|\,\hat v\) (same resulting \(a\) within tolerance).  
2. Pure radial or normal burn changes elements differently from prograde (assert at least one clear inequality, e.g. inclination change for normal on a suitable orbit).  
3. Prior inertial Δv tests still pass.

### 3) Manoeuvre node **[required]**

A pure data record + executor:

| Field | Meaning |
|---|---|
| `UT` | burn epoch (seconds, same clock as vessel UT) |
| `DeltaVPrograde`, `DeltaVNormal`, `DeltaVRadial` | m/s in **orbital local** frame at burn time |

```text
ExecuteManoeuvre(vessel, bodies, bodyPositions, node, maxStep) → vessel'
```

Behaviour:

1. If `node.UT < vessel.UT` → error (or documented reject).  
2. `Propagate` rails from current UT to `node.UT` with `maxStep`.  
3. Apply local-frame impulsive burn at that state.  
4. Return vessel (UT should equal `node.UT` after success).

**Tests:**

1. Future prograde node on circular orbit: after execute, \(a\) increased; UT == node.UT.  
2. Node at current UT: no propagation, burn only.  
3. Past UT: throws / fails as documented.  
4. Optional: two sequential nodes (execute first, then second) — nice but not required if one is solid.

Do **not** build a planner/optimizer (Lambert, porkchop, etc.).

### Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

All prior + new basis / local burn / manoeuvre tests green. No install.

---

## Stretch (at most one)

**A.** Predicted post-burn elements without mutating vessel (`PreviewManoeuvre` → elements or vessel copy).  

**B.** Sibling moon deepest-SOI.  

**C.** Map situation enum ↔ save-like tokens as **data literals only** if you quote them as contract strings — optional; neutral names remain fine.

---

## Out of scope

- Continuous thrust / force integration  
- Atmosphere, aero, resources, staging  
- Stock body catalogue  
- Unity / map UI  
- Transfer solvers  
- Residual `.mu`  

---

## When finished

Update **`STATUS.md`**: paths, tests, doc gaps, skipped. Stop for a new `NEXT.md`.

---

## Human hand-off

```text
Working directory: Periapsis repo root
Instruction: Follow NEXT.md only.
```
