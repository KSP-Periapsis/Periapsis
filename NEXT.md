# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** config catalogues + time to true anomaly — **accepted** (`STATUS.md`; 110 sim + 44 data green).

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths; no game assets in git.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. Synthetic μ / bodies only. No stock catalogue claims.
7. Keep **all existing tests green**.
8. Prefer small commits.

---

## Already done (do not re-do)

Catalogue configs, true-anomaly timing, Hohmann planner, full rails/physics stack.  
**This brief:** relative phasing between two coplanar circular vessels + wait-then-Hohmann, plus sibling SOI.

Reuse: `TrueAnomalyTiming`, `HohmannTransfer` / `HohmannPlanner`, `RailsPropagator`, `SphereOfInfluence`, `BodyCatalogueConfig`.

---

## Primary task — relative phase + intercept Hohmann

### Read

1. `docs/09-simulation-core.md` §2.10 (transfers — extend with **phasing**, still textbook)
2. Existing `HohmannPlanner`, `TrueAnomalyTiming`, `RailsVessel`

### 1) Coplanar circular phase angle **[required]**

For two vessels (or one vessel + target orbit radius with a target true anomaly / position on that circle) about the **same** body, coplanar circular:

```text
PhaseAngle(chaserTrueAnomaly, targetTrueAnomaly) → Δθ in (-π, π] or [0, 2π)
```

Document the sign convention (e.g. positive = target ahead in the prograde sense).

Also:

```text
PhaseAngleFromStates(r1, v1, r2, v2) 
```

using planar angles from position (and optionally velocity to resolve plane). Reject non-coplanar beyond a small inclination/ mutual plane tolerance (throw or return false — test coplanar only for success path).

**Tests:** known 0, ±90°, 180° fixtures.

### 2) Time until Hohmann departure phase **[required]**

For coplanar circular orbits radii \(r_1\) (chaser) and \(r_2\) (target **orbit**, not necessarily a second ship):

Textbook: lead/lag angle for Hohmann intercept with a target already on the outer/inner circular orbit.

Implement:

```text
HohmannPhase.RequiredLeadAngle(r1, r2) → φ   // radians, document formula
TimeToHohmannPhase(chaserElements, targetTrueAnomaly, μ, r2) → Δt ≥ 0
```

Or equivalent API: given chaser circular elements and a target angle on the \(r_2\) circle (or second circular vessel’s anomaly), return wait time until the relative phase matches the Hohmann lead angle, then departure can be `PlanHohmann` / `ExecuteHohmann`.

**Minimum viable:**

- Target is a **circular orbit** at \(r_2\) with a known true anomaly as a function of time (mean motion \(n_2\)):  
  \(\nu_2(t) = \nu_{20} + n_2 t\).  
- Chaser circular at \(r_1\), \(\nu_1(t) = \nu_{10} + n_1 t\).  
- Solve smallest \(\Delta t \ge 0\) such that relative phase equals required Hohmann phase (mod \(2\pi\)).

**Tests:**

1. Formula for lead angle matches textbook for \(r_2 = 2 r_1\) within tight tolerance.  
2. Construct geometry already at correct phase → `TimeToHohmannPhase` ≈ 0.  
3. Construct geometry 90° off → wait time positive; after `Propagate(Δt)`, phase matches within tolerance.  
4. Then `ExecuteHohmann` (existing) reaches near-circular \(r_2\) as before.

### 3) Two-vessel relative helper **[required]**

```text
RelativeState(chaser, target, μ or bodies) → { r_rel, v_rel }  // same body frame
```

**Test:** target fixed on circular orbit; chaser same orbit different anomaly → \|r_rel\| matches chord length.

### 4) Sibling moon SOI **[required]**

Using catalogue or hand-built bodies: parent + **two** children with different SOI radii/positions.

**Test:** `SelectDominant` picks the deeper/closer child when inside both or the correct one when only in one (document deepest-vs-closest rule you implement; prefer **smallest enclosing SOI** / deepest in tree when nested, and when siblings overlap pick **closest centre** or **smallest R_SOI** — **state the rule and test it**).

### Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install. Update `sim/README.md` with phase sign convention and Hohmann lead-angle formula.

---

## Stretch (at most one)

**A.** CLI `--root` count of `RESOURCE_DEFINITION` in GameData.  
**B.** Tabular atmosphere from config.  
**C.** Hyperbolic time-to-true-anomaly (limited).

---

## Out of scope

- Full Lambert / non-coplanar rendezvous  
- Stock ephemerides  
- Docking constraints / capture radius gameplay  
- Unity  
- Residual `.mu`  
- Patch language  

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
