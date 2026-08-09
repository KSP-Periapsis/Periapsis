# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** resources + rocket-equation thrust — **accepted** (`STATUS.md`; 82 sim + 44 data green).

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths; no game assets in git.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. Atmosphere / drag models in this brief are **synthetic design models** for engineering tests. Do **not** claim stock fidelity or load stock body atmosphere tables (`docs/09` Q1 still open).
7. Keep **all existing tests green**.
8. Prefer small commits.

---

## Already done (do not re-do)

| Area | Notes |
|---|---|
| Rails / manoeuvres / Hohmann | `sim/Orbit`, `sim/Vessel` |
| RK4 physics, handoff, FlightSession | `sim/Physics/` |
| Resources + SimpleThruster + PoweredPhysics | `sim/Resources/`, `PoweredPhysics` |

Skim how `a_extra` is applied in physics before wiring drag.

---

## Primary task — simple atmosphere sample + drag force

### Read

1. `docs/09-simulation-core.md` §2.5 (atmosphere sampling shape), §2.6 (drag dimensional skeleton only)
2. `docs/01` §6 (curve key idea) — **optional**; exponential model is enough for primary
3. Existing `BodyRecord` (optional radius already exists)

### 1) Atmosphere model **[required]**

Minimal interface, e.g.:

```text
Sample(altitude) → { Density, (optional Pressure, Temperature) }
```

Implement at least one:

**Exponential (required minimum):**

\[
\rho(h) = \rho_0 \exp(-h/H) \quad \text{for } 0 \le h < h_{\mathrm{top}},\quad
\rho = 0 \text{ for } h \ge h_{\mathrm{top}},\quad
\text{define } h < 0 \text{ (clamp to } \rho_0 \text{ or sea-level — document)}
\]

Parameters on a small record attached to a body or passed explicitly: \(\rho_0\), scale height \(H\), top \(h_{\mathrm{top}}\).

Altitude: \(h = \|r\| - R\) using body equatorial radius when set; if radius missing, tests must supply \(R\) or absolute \(\|r\|\) policy — **prefer requiring \(R\)** for atmosphere-enabled bodies.

**Tests:** \(\rho(0)=\rho_0\); \(\rho(h_{\mathrm{top}})=0\) (or at/above); monotone decrease with \(h\).

### 2) Drag acceleration **[required]**

Simple model (no lift, no cubes):

\[
F_d = -\tfrac{1}{2} \rho \|v_{\mathrm{rel}}\|^2 C_d A \, \hat v_{\mathrm{rel}}
\qquad
a_d = F_d / m
\]

- \(v_{\mathrm{rel}}\): for this brief use **inertial velocity relative to body centre** (no atmosphere co-rotation — document; co-rotation is `[P]` open in docs).  
- \(C_d, A\): constants on a simple aero profile record.  
- \(m\): current vessel mass (from `ResourceInventory` if present, else physics mass).

**Tests:**

1. In vacuum (\(\rho=0\)) drag acceleration is zero.  
2. Head-on velocity: drag opposes \(v\).  
3. Doubling \(A\) or \(C_d\) doubles \(\|a_d\|\) at fixed state.  
4. Higher density (lower altitude) increases drag magnitude.

### 3) Wire into physics **[required]**

Each physics step (or powered step):

\[
a_{\mathrm{extra,total}} = a_{\mathrm{thrust}} + a_{\mathrm{drag}}
\]

(order/sum documented). When thruster off and drag → 0 above atmosphere, handoff-to-rails can still occur under existing policy.

**Integration tests:**

1. Circular orbit **in vacuum** (no atmosphere or \(h > h_{\mathrm{top}}\)): behaviour unchanged vs prior (smoke / reuse tolerance).  
2. Low circular-ish state **inside** atmosphere with drag, no thrust: specific energy decreases over time (assert energy drop).  
3. Ballistic suborbital arc with drag falls short of vacuum arc (compare apoapsis or range proxy with same IC).  
4. All prior tests green.

### 4) Docs

Update `sim/README.md`: atmosphere parameters, drag formula, no co-rotation, not stock.

### Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install.

---

## Stretch (at most one)

**A.** Linear interpolate density from a small sorted `(h, ρ)` table (piecewise linear), in addition to exponential.  

**B.** Parse `RESOURCE_DEFINITION` density from a config string snippet into `ResourceDefinition`.  

**C.** Multi-tank drain order = list order for the thruster.

---

## Out of scope

- Stock atmosphere curves / body catalogue  
- Lift, drag cubes, mach curves (`Physics.cfg`)  
- Heating / ablation  
- Wind / rotating atmosphere  
- Unity  
- Residual `.mu`  
- Full `flowMode` graph  

---

## When finished

Update **`STATUS.md`**. Stop for a new `NEXT.md`.

---

## Human hand-off

```text
Working directory: Periapsis repo root
Instruction: Follow NEXT.md only.
```
