# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** point-mass physics + rails handoff — **accepted** (`STATUS.md`; 73 sim + 44 data green).

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths; no game assets in git.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. No inventing stock body constants or stock `flowMode` algorithms (`docs/09` Q4 still open). Use **simple local tank drain** only.
7. Keep **all existing tests green**.
8. Prefer small commits.

---

## Already done (do not re-do)

| Area | Notes |
|---|---|
| Full rails / manoeuvre / Hohmann stack | `sim/Orbit`, `sim/Vessel` |
| RK4 physics + FlightSession handoff | `sim/Physics/` |
| Config parse | `data/Config` — optional for this brief |

This brief adds **resources + variable-mass thrust**, not more orbital geometry.

---

## Primary task — resources + rocket-equation thrust

### Read

1. `docs/09-simulation-core.md` §1.6 (resource definitions, mass coupling formula), §2.9 (conservation / flow — implement **local tank only**)
2. `docs/09` §2.2 / existing physics integrator (extra acceleration hook)
3. Optional: `docs/01` resource table examples as **shape** of definitions (name, density) — do not require loading stock `ResourcesGeneric.cfg` unless you choose stretch B

### 1) Resource model **[required]**

Types (names yours):

```text
ResourceDefinition { Name, Density }  // density in mass per resource unit (same units as docs/09 table conceptually)
ResourceTank { Definition or name, Amount, MaxAmount }
```

Vessel / physics mass:

\[
m = m_{\mathrm{dry}} + \sum_i \rho_i q_i
\]

with \(m \ge m_{\min} > 0\) (clamp or throw — document; prefer throw on non-positive dry mass at construction).

**Tests:**

1. Empty tanks → mass = dry.  
2. Fill tank → mass increases by \(\rho \times q\).  
3. Density 0 resource (like electric-style) does not change mass.

### 2) Simple thruster **[required]**

Synthetic constants (SI design, **not** stock claims):

| Symbol | Meaning | Suggested default |
|---|---|---|
| \(I_{sp}\) | specific impulse (s) | test-chosen |
| \(g_0\) | 9.80665 m/s² | fixed standard |
| \(\dot m\) | propellant mass flow (kg/s) when firing | test-chosen |
| direction | unit vector inertial **or** prograde at fire time | document |

Thrust magnitude \(F = I_{sp} g_0 \dot m\) (mass flow of **propellant mass**, not resource units).  
If resource density \(\rho > 0\), resource drain rate \(\dot q = \dot m / \rho\).  
If \(\rho = 0\), thruster may not use that resource for mass flow (reject or ignore — document).

While firing over a physics step of duration \(\Delta t\):

- Consume \(\min(q, \dot q \Delta t)\) (or integrate consistently if mass varies mid-step — simple **forward Euler on propellant** is OK if documented).  
- Acceleration \(a_{\mathrm{thrust}} = (F / m) \hat u\) using mass at start of step (or average — document).  
- If propellant exhausted mid-step, either split the step or zero thrust for full step after empty — pick one; test “stops when empty.”

### 3) Wire into physics **[required]**

Extend `PhysicsStep` / `FlightSession` (or a small wrapper) so that:

- Optional thruster can supply \(a_{\mathrm{extra}}\) each step  
- Mass updates as propellant depletes  
- Handoff policy still sees near-zero \(a_{\mathrm{extra}}\) when thruster off  

**Tests:**

1. **Rocket equation check:** vacuum burn, no gravity (or \(\mu\to 0\) / gravity disabled flag for this test only):  
   \(\Delta v \approx I_{sp} g_0 \ln(m_0/m_f)\) within a few percent for moderate propellant fraction.  
2. With gravity on circular orbit, short prograde burn raises \(a\) or energy (assert inequality).  
3. Tank empties → further steps have zero thrust; amount stays 0.  
4. Mass after burn matches dry + residual propellant.  
5. All prior tests green.

### 4) Docs in tree

Update `sim/README.md` with mass formula, \(g_0\), drain policy, and that `flowMode` vessel-wide routing is **not** implemented.

### Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install required for primary.

---

## Stretch (at most one)

**A.** Parse a minimal `RESOURCE_DEFINITION`-like snippet via config parser into `ResourceDefinition` (name + density only).  

**B.** Sibling moon deepest-SOI.  

**C.** Multiple tanks of same resource: drain order = list order (document).

---

## Out of scope

- Stock `flowMode` graph algorithms (`STAGE_PRIORITY_FLOW`, etc.)  
- Cross-feed, staging  
- Atmosphere / aero / heating  
- Full engine `atmosphereCurve` Isp  
- Unity  
- Residual `.mu`  
- Loading stock resource cfg from install (unless stretch A with a **string snippet**, not `--root`)  

---

## When finished

Update **`STATUS.md`**. Stop for a new `NEXT.md`.

---

## Human hand-off

```text
Working directory: Periapsis repo root
Instruction: Follow NEXT.md only.
```
