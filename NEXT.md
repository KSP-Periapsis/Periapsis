# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** thruster MODULE + `--activate-stage-at` — **accepted** (`STATUS.md`; 94 data + 199 sim green).

**Unity:** still deferred.

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, `content/`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. Demo content stays **synthetic** (not stock).
7. Keep **all existing tests green**.
8. Prefer small commits. No Unity.

---

## Gaps this brief targets

| Gap | Deliverable |
|---|---|
| Headless has continuous thrust only | Impulsive Δv on rails (reuse sim helpers) |
| Manoeuvre stack not on CLI | Minimal prograde/normal/radial burn flags |
| No semi-major-axis check from CLI | Print orbit elements after burn (or test-only) |

Not this brief: stock µ, joints, full flowMode, residual `.mu`, Unity, `forbidsMod`, multi-vessel Headless, finite-burn guidance.

---

## Already done (reuse)

| Area | Location |
|---|---|
| Orbital basis P/N/R | `sim/Orbit/OrbitalBasis.cs` |
| Impulsive / manoeuvre execute | `RailsPropagator`, `ManoeuvreNode` |
| Hohmann planner | `HohmannPlanner` (optional stretch only) |
| Headless rails + dual-mode | `tools/Headless` |
| Demo craft wet spawn | `content/demo-*` |

---

## Primary task A — impulsive Δv flags **[required]**

Add Headless flags for a **single** impulsive burn in the **orbital local** frame (prograde / normal / radial-out), applied on **rails** (or on the rails branch of `FlightSession` after handoff — simplest path: **rails-only session**, ignore thruster for this burn).

Suggested CLI:

```text
dotnet run --project tools/Headless -- --steps 10 --dt 1 --dv-prograde 50
dotnet run --project tools/Headless -- --steps 20 --dt 1 --dv-prograde 100 --dv-at 5
dotnet run --project tools/Headless -- --dv-prograde 10 --dv-normal 0 --dv-radial 0 --steps 5
```

| Flag | Meaning |
|---|---|
| `--dv-prograde <m/s>` | Signed Δv along prograde (default 0) |
| `--dv-normal <m/s>` | Signed Δv along orbit normal (default 0) |
| `--dv-radial <m/s>` | Signed Δv along radial-out (default 0) |
| `--dv-at <UT>` | Apply once when UT ≥ this (default: **0** = at session start / first opportunity) |

Rules:

1. If all three Δv components are 0, behaviour is unchanged (no burn).  
2. Apply **once** (same single-fire pattern as `--activate-stage-at`).  
3. Reuse existing rails impulsive helpers — do **not** invent a new integrator.  
4. After burn, vessel stays on rails; subsequent `--steps` propagate Kepler.  
5. Interaction with `--physics`: document one clear policy:
   - **Preferred:** impulsive Δv requires rails mode (error if `--physics` without handoff path), **or**
   - Apply only after handoff / only when mode is rails.  
   Pick one; tests should cover the happy path on rails (no `--physics`).  
6. stderr once: `dv: applied prograde=… normal=… radial=… UT=…` (or similar).

**Tests:**

1. Circular demo orbit, `--dv-prograde` positive small burn → semi-major axis **increases** (or apoapsis up) vs pre-burn.  
2. `--dv-at` deferred: elements unchanged until threshold, then change.  
3. Zero Δv → no element change.  
4. Existing physics-burn and stage-at tests still pass.

---

## Primary task B — print orbit snapshot **[required]**

When an impulsive Δv is requested (any non-zero component), print once **after** application (stdout or stderr — document):

- UT  
- SMA (or periapsis/apoapsis radii)  
- eccentricity  
- situation if already available  

Enough for a human to see the burn “worked”. Unit tests may assert elements via API rather than scraping stdout.

If you already print state lines each step, enriching one line after burn is fine.

---

## Primary task C — docs **[required]**

1. Root `README.md` — example impulsive line.  
2. `content/README.md` or Headless help text — flag table.  
3. Note units: m/s, UT seconds, orbital local frame (P/N/R).

---

## Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 15 --dt 1 --dv-prograde 80 --dv-at 2
# rails demo craft; burn at UT≥2; SMA rises; further steps on new ellipse
```

---

## Stretch (at most one)

**A.** `--hohmann-to-alt <m>` using `HohmannPlanner` (circular to circular, demo µ).  
**B.** `forbidsMod` on `@PATCH`.  
**C.** `--isp` / `--mass-flow` CLI overrides for continuous burn.

---

## Out of scope

- Finite-burn steering to match impulsive Δv  
- Multi-node manoeuvre queue UI  
- Unity  
- Stock body catalogue  
- Joints / residual `.mu`  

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
