# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** orbital local frame + manoeuvre node — **accepted** (`STATUS.md`; 58 sim + 44 data green).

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
| Rails multi-step, SOI, ellipse/hyperbola | `sim/` |
| Inertial + **local** Δv, `ExecuteManoeuvre` | `RailsPropagator`, `OrbitalBasis`, `ManoeuvreNode` |
| `ORBIT` config map | `OrbitConfigMap` |

Skim `OrbitalBasis`, `ManoeuvreNode`, and `ExecuteManoeuvre` before extending.

---

## Primary task — preview manoeuvre + coplanar Hohmann

### Read

1. `docs/09-simulation-core.md` §2.10 (manoeuvre / transfer solving — textbook Hohmann is in scope as *transfer solving*, not UI)
2. Your existing burn/propagate APIs (reuse; single code path for burns)

### 1) Preview manoeuvre **[required]**

```text
PreviewManoeuvre(vessel, bodies, bodyPositions, node, maxStep) → RailsVessel  // or elements+UT snapshot
```

- Same semantics as `ExecuteManoeuvre`, but **must not mutate** the input vessel (operate on a copy / immutable update).
- `ExecuteManoeuvre` may call the same core as Preview then replace, or share a private helper — avoid duplicated physics.

**Tests:**

1. After Preview, original vessel UT/elements unchanged (deep equality or field checks).  
2. Preview result equals Execute result on a clone (within tolerance).

### 2) Coplanar Hohmann transfer (circular → circular) **[required]**

Pure function / planner that **does not** require stock data:

**Inputs (synthetic):**

- \(\mu\)  
- \(r_1 > 0\), \(r_2 > 0\) (circular radii about the same body)  
- Optional: current true anomaly / mean anomaly of a circular vessel at \(r_1\) if you need phase; for Δv magnitudes alone, radii + μ suffice  

**Outputs (document formulae in `sim/README.md` or code comments):**

| Quantity | Meaning |
|---|---|
| \(\Delta v_1\) | prograde (or retrograde if \(r_2 < r_1\)) burn magnitude at inner/first circular orbit |
| \(\Delta v_2\) | circularisation burn magnitude at second radius |
| \(a_t\) | transfer ellipse semi-major axis \((r_1+r_2)/2\) |
| \(T_t\) | transfer time (half period of transfer ellipse) |

Use standard textbook Hohmann relations. Sign convention: report **signed prograde components** (positive prograde raises orbit when going outward).

**Tests (numeric):**

1. Known fixture: e.g. \(r_2 = 2 r_1\) — check \(a_t = 1.5 r_1\), \(\Delta v_1,\Delta v_2 > 0\), and energy/vis-viva consistency at peri/apo of transfer.  
2. Inward transfer \(r_2 < r_1\): first burn retrograde (negative prograde).  
3. Reject non-positive radii / equal radii (or zero burns) with clear behaviour.

### 3) Execute Hohmann as two manoeuvre nodes **[required]**

Given a vessel on a **circular** orbit about a synthetic body (construct with your two-body helpers; assert \(e \approx 0\)):

```text
PlanHohmann(vessel, bodies, bodyPositions, targetRadius, maxStep) → (node1, node2)
// or return planned nodes + optional execute
ExecuteHohmann(...) → vessel'   // applies both burns via existing manoeuvre path
```

Behaviour:

1. Compute \(\Delta v_1, \Delta v_2, T_t\) for current circular radius → `targetRadius` (use \(\|r\|\) or elements \(a\) when \(e\approx 0\)).  
2. `node1` at **current UT** (or next convenient epoch you document): local Δv = \((\Delta v_1, 0, 0)\).  
3. After first burn, vessel is on transfer ellipse; `node2` at UT = UT₁ + \(T_t\) with local Δv = \((\Delta v_2, 0, 0)\) evaluated in the **basis at burn 2** (ExecuteManoeuvre already rebuilds basis at burn time — good).  
4. Execute node1 then node2 via existing APIs (Propagate between them is inside ExecuteManoeuvre).

**Tests:**

1. Outward Hohmann: final orbit nearly circular at \(\approx r_2\) (\(e\) small, \(a \approx r_2\)) within reasonable tolerance.  
2. Inward Hohmann similarly.  
3. Preview of node1 does not mutate vessel before execute.  
4. All prior tests green.

**Tolerance note:** numerical Kepler + finite steps mean \(e\) won’t be machine-zero; use e.g. \(e < 10^{-3}\) or relative radius error \(< 10^{-3}\) unless you can tighten easily — document chosen thresholds in tests.

### Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install. Synthetic μ only.

---

## Stretch (at most one)

**A.** Bi-elliptic transfer Δv comparison helper for one radius triple (textbook).  
**B.** Sibling moon deepest-SOI.  
**C.** Simple “time to true anomaly” along current ellipse (for phasing later).

---

## Out of scope

- Lambert / non-coplanar transfers  
- Continuous thrust  
- Atmosphere, aero, resources  
- Stock bodies / install  
- Unity / map UI  
- Residual `.mu`  

---

## When finished

Update **`STATUS.md`**. Stop for a new `NEXT.md`.

---

## Human hand-off

```text
Working directory: Periapsis repo root
Instruction: Follow NEXT.md only.
```
