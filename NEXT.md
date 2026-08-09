# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** manoeuvre preview + Hohmann — **accepted** (`STATUS.md`; 66 sim + 44 data green).

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths; no game assets in git.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. No inventing stock body constants or open/`[H]` stock behaviour. **Handoff thresholds in this brief are synthetic design constants** — document them; do not claim they match the reference game.
7. Keep **all existing tests green**.
8. Prefer small commits.

---

## Already done (do not re-do)

Rails stack is strong: two-body, SOI, multi-step rails, local/inertial Δv, manoeuvres, Hohmann, `ORBIT` map.  
**This brief adds a minimal physics (force) path and a handoff**, not more transfer planners.

---

## Primary task — point-mass physics + rails handoff

### Read

1. `docs/09-simulation-core.md` §2.2 (two-body acceleration), §2.4 (rails vs physics + handoff)  
2. Existing `RailsVessel` / propagator patterns (reuse types where sensible)

### 1) Physics state **[required]**

A vessel mode for numerical integration (name yours), carrying at least:

| Field | Role |
|---|---|
| Dominant body id | attractor for gravity |
| Inertial \(r, v\) | relative to dominant body centre (same convention as rails/SOI) |
| UT | mission time |
| Optional mass \(m > 0\) | for thrust acceleration if you model force; or store acceleration directly |

Gravity acceleration (single attractor):

\[
a_g = -\mu \frac{r}{\|r\|^3}
\]

No third bodies, no atmosphere, no drag in this brief.

### 2) Integrator **[required]**

Fixed-step integrator (RK4 recommended; leapfrog/velocity Verlet also fine if documented):

```text
PhysicsStep(state, μ, Δt, a_extra?) → state'
```

- \(a = a_g + a_{\mathrm{extra}}\) with \(a_{\mathrm{extra}}\) default zero  
- Optional constant inertial thrust acceleration for tests (e.g. small prograde boost)

**Tests:**

1. Circular orbit initial conditions: after several periods with small steps, radius stays near \(a\) within a documented tolerance (energy/radius drift bound).  
2. Compare short coast (no thrust) physics vs rails over a fraction of a period: positions agree within a modest tolerance (physics will drift more — pick fair thresholds, document them).  
3. With constant thrust acceleration, energy increases (escape or rising apoapsis).

### 3) Dual-mode vessel / session **[required]**

A thin façade or extended vessel that can be in **Rails** or **Physics**:

| Mode | Advancement |
|---|---|
| Rails | existing `Propagate` / manoeuvres |
| Physics | `PhysicsStep` loop |

```text
SetMode(...)
Advance(Δt or to UT, maxStep)  // dispatches on mode
```

### 4) Handoff rules **[required — synthetic thresholds]**

Implement **documented design constants** (not stock-claimed), e.g. in a small `HandoffPolicy` record:

| Parameter | Example default (you may tune) | Role |
|---|---|---|
| `PhysicsToRailsMaxExtraAccel` | small m/s² | if \(\|a_{\mathrm{extra}}\|\) below this for N steps, allow rails |
| `MinAltitudeForRails` | use optional body radius: \(\|r\| - R > h_{\min}\) | do not rails into surface; if no \(R\), skip altitude gate |

**Transitions:**

1. **Physics → Rails:** when policy says coasting and above min altitude: re-elementise from \((r,v)\), set mode Rails.  
2. **Rails → Physics:** explicit API `EnterPhysics()` (e.g. before applying continuous thrust), or when \(a_{\mathrm{extra}} \neq 0\).

**Tests:**

1. Circular coast in physics → handoff to rails → elements finite; continue on rails.  
2. Rails → enter physics → short thrust → back to rails (if policy allows) or remain physics if still thrusting.  
3. SOI: still call `SelectDominant` occasionally in physics (e.g. each step or each handoff); at least one test that physics coast near a fixed child body can change dominant using existing SOI helpers.

Keep child body **fixed** in tests if that matches prior fixtures.

### Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

All prior tests + new physics/handoff tests green. No install. Update `sim/README.md` with integrator choice, frame, and handoff constants.

---

## Stretch (at most one)

**A.** Simple specific impulse thrust: \(\dot m\), \(a = (I_{sp} g_0 \dot m / m) \hat v\) with synthetic \(g_0=9.80665\) — document as SI design, not stock.  
**B.** Sibling moon deepest-SOI under physics steps.  
**C.** Bi-elliptic Δv comparison helper (pure orbital, no physics).

---

## Out of scope

- Atmosphere, drag, lift, heating  
- Multibody structural joints  
- Stock μ catalogue  
- Unity  
- Full time-warp UI ladder  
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
