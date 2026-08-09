# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** simple atmosphere + drag — **accepted** (`STATUS.md`; 92 sim + 44 data green).

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths; no game assets in git.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. All scenarios stay **synthetic** (μ, atmosphere, Cd·A, Isp). No stock body tables.
7. Keep **all existing tests green**.
8. Prefer small commits.

---

## Already done (do not re-do)

You already have a large sim surface: rails, SOI, manoeuvres, Hohmann, RK4 physics, handoff, resources/thrust, exponential atmosphere, drag.  
**This brief glues them** with staging + one end-to-end smoke scenario — not a new physics domain.

Skim: `FlightSession`, `PoweredPhysics`, `ResourceInventory`, `SimpleThruster`, `ExponentialAtmosphere`, `RailsPropagator`.

---

## Primary task — staging + multi-tank drain + ascent smoke

### Read

1. `docs/09-simulation-core.md` §2.8 (graph cut / decouple — **mass/tank jettison only**, no structural solver), §2.9 (resources)
2. Existing resource + powered physics APIs

### 1) Multi-tank drain order **[required]**

When multiple tanks hold the same resource name:

- Drain in **list order** (first tank with amount > 0).
- Document in `sim/README.md`.

**Tests:** two tanks A then B; thruster empties A before B; mass tracks correctly.

### 2) Staging / jettison **[required]**

Minimal API (names yours), e.g. on inventory or a small `StageStack`:

```text
Jettison(dryMassToDrop, tanksToRemove) → inventory'
// or detach a "stage" record: dry mass + tank list
```

Rules:

- After jettison, vessel dry mass decreases by dropped dry mass (≥ ε remaining dry mass).  
- Removed tanks no longer contribute mass or propellant.  
- No staging tree UI; no part graph — **bookkeeping only**.

**Tests:**

1. Jettison empty tanks + dry mass → mass drops by dry amount.  
2. Jettison tank with propellant → lose that propellant mass too.  
3. Cannot drive dry mass to ≤ 0.

### 3) End-to-end ascent smoke (synthetic) **[required]**

One integration test (or small fixture class) that runs **without** an install:

**Setup (example — tune freely, document numbers in test):**

- Body: μ synthetic, R set, exponential atmosphere with finite \(h_{\mathrm{top}}\)  
- Vessel: dry mass, propellant tank, thruster, aero profile  
- Start: near surface (\(h \approx 0\) or small), mostly vertical or slight loft inertial direction  

**Sequence:**

1. **Physics mode:** fire thruster while atmosphere may apply drag; integrate until either  
   - propellant low / burnout, or  
   - altitude \(> h_{\mathrm{top}}\) and thrust off long enough for handoff policy, or  
   - a fixed UT budget (fail test if never leaves dense air reasonably)  
2. **Handoff to rails** when policy allows (above atmosphere, coasting).  
3. If not yet roughly circular, apply **one** prograde impulsive burn or a small manoeuvre (existing APIs) to raise apoapsis / circularise enough that:  
   - situation is **BoundEllipse** (or energy bound), and  
   - periapsis altitude \(> h_{\mathrm{top}}\) (no longer intersecting the atmosphere top)  

**Assert (pick achievable thresholds, document them):**

- Peak altitude during burn or after > some fraction of \(h_{\mathrm{top}}\)  
- Final mode is Rails (or Physics only if you document why handoff blocked)  
- Final orbit bound with periapsis above atmosphere top  
- Mass decreased by propellant used; staging optional mid-ascent (nice: jettison a dry “booster” mass once)

This is a **smoke test of composition**, not a fidelity launch to stock orbit.

### Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

All prior tests + multi-tank + jettison + ascent smoke green. No install.

Update `sim/README.md` with staging/drain notes and a one-paragraph description of the ascent smoke.

---

## Stretch (at most one)

**A.** Piecewise-linear density table atmosphere (in addition to exponential).  
**B.** Sibling moon deepest-SOI under the ascent or a separate test.  
**C.** Parse `RESOURCE_DEFINITION` name+density from a config string snippet.

---

## Out of scope

- Stock atmospheres, drag cubes, heating  
- Real part attachment graph / decoupler modules  
- `flowMode` vessel search  
- Unity  
- Residual `.mu`  
- Full career / contracts  

---

## When finished

Update **`STATUS.md`**. Stop for a new `NEXT.md`.

---

## Human hand-off

```text
Working directory: Periapsis repo root
Instruction: Follow NEXT.md only.
```

No doubt intended — `NEXT.md` is this file after the orchestrator commit.
