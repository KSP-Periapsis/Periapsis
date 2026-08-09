# NEXT — implementer brief (clean-room)

**Audience:** an implementer (human or AI) working **only** in the `Periapsis/` tree.  
**Orchestrator:** a separate session maintains specs elsewhere; you do **not** need that context.  
**This file is the task.** Follow it. Do not invent a larger roadmap.

---

## Hard constraints

1. Work **only** under this repository root (the `Periapsis` git repo). Do not browse parent directories.
2. Use **only**:
   - code already in `data/`, `tools/`, `tests/`
   - specifications under `docs/`
   - this `NEXT.md` and `README.md`
3. Do **not** open, search, or cite paths outside this repo (especially anything that looks like decompiled, reconstructed, or merged game source). If you are unsure whether a path is allowed: **it is not.**
3b. Prefer normal git commits on `main` (or a short-lived branch) for your work. Do not rewrite published history.
4. Do **not** hardcode a game install path. Optional `--root` only when validating data loaders.
5. Do **not** put original-game trademarks in new identifiers or prose (`docs/06-terminology.md`, `docs/CONTRIBUTING.md`). Data literals that loaders must match stay as quoted strings only.
6. Where `docs/` mark something `[H]`, open, or “needs observation,” **do not invent stock behaviour**. Use synthetic test data or leave a clear `// TODO(docs)` / test skip with a reason.
7. Prefer small, reviewable commits of structure + tests. Prefer extending patterns already in the repo.

---

## Current product state (do not re-do)

Already in tree and green under tests / prior corpus runs:

| Area | Location |
|---|---|
| Config container parse/write | `data/Config/` |
| Texture stem resolve | `data/Texture/` |
| `.mu` structural reader | `data/Model/` |
| Validator CLI | `tools/Validate/` |
| Unit tests | `tests/Periapsis.Data.Tests/` |

You may fix bugs you hit while integrating, but the **primary task is not** re-implementing the data layer.

---

## Primary task — `sim/` skeleton: frames + Kepler (no install required)

Read first:

1. `docs/09-simulation-core.md` — §1.1 (frames / projection), §1.3 (`ORBIT` field units), §2.1–§2.2 (invariants + two-body maths)
2. `docs/07-architecture-decisions.md` — ADR-001, ADR-002 (sim owns float64; no engine types in sim)
3. `docs/04-specification-standard.md` — confidence; do not over-claim

### Deliverables

1. **New project** `sim/Periapsis.Sim.csproj` (net8.0 class library).
   - **Zero** references to Unity (or any engine) assemblies.
   - May reference `data/` only if needed; for this task it should **not** need `data/` (pure maths). Prefer no project reference unless you have a clear reason.

2. **Frames / vectors (minimal):**
   - Double-precision 3-vectors (and optionally quaternions if small and useful).
   - Documented frame ids as an enum or constants matching the *roles* in `docs/09` §1.1 (star-inertial, body-inertial, body-fixed, vessel-local — names are project vocabulary, not game marks).
   - Pure function:  
     `ProjectToCameraLocal(worldPosition, cameraOrigin) → float3`  
     as `float` cast of `(world - origin)` per `docs/09` §1.1. Unit test identity and a large-offset case.

3. **Orbital elements record** matching save field *meanings* in `docs/09` §1.3:
   - Semi-major axis (m), eccentricity, inclination, AoP, LAN, mean anomaly, epoch, body ref id.
   - **Units:** inclination / AoP / LAN in **degrees** when crossing the save-shaped boundary; mean anomaly in **radians**. Internally you may use radians everywhere if you convert at the boundary — document which you chose in a short `sim/README.md`.

4. **Two-body conversions** (textbook; any standard algorithm is fine if tests pass):
   - State vector \((r, v)\) ↔ classical elements for a given \(\mu\).
   - At least **elliptical** orbits with \(0 \le e < 1 - \varepsilon\).
   - Guard degenerate cases (near-circular / near-equatorial) without throwing on normal tests — freeze conventional zeros as in `docs/09` §2.2.

5. **On-rails propagation** for ellipses:
   - Given elements + \(\mu\) + time, produce \((r, v)\) at that time (Kepler / universal variable / equivalent).
   - Closed-form checks: circular period \(T = 2\pi\sqrt{a^3/\mu}\); periapsis / apoapsis radii \(a(1\pm e)\).

6. **Synthetic body only** for tests, e.g.:
   - \(\mu = 3.986004418 \times 10^{14}\) (Earth-like textbook value) **or** any fixed \(\mu\) you document in tests.
   - Do **not** claim these are stock game body constants. Stock catalogue is still open in `docs/09` Q1.

7. **Tests** under `tests/Periapsis.Sim.Tests/`:
   - Round-trip state → elements → state within a tight relative tolerance (e.g. \(10^{-9}\) relative on positions for a gentle ellipse).
   - Circular orbit: period and constant radius.
   - Projection helper tests.
   - Wire into `Periapsis.sln`.

8. **Solution / README**
   - Add the new projects to `Periapsis.sln`.
   - Add a short `sim/README.md`: what is in/out of scope, unit conventions, how to run tests.

### Acceptance (primary)

```text
cd Periapsis
dotnet test Periapsis.sln
```

- All existing data tests still pass.
- New sim tests pass (aim for a solid handful, not one token test).
- `sim/` has **no** engine package references.
- No game install required for this task.

### Explicitly out of scope for this brief

- Patched conics / SOI transitions  
- Atmosphere, aero, thermal, resources  
- Unity / rendering / shaders  
- Loading stock body \(\mu\) from the install  
- Config patching / plugins  
- Fixing the one residual `.mu` file  
- Anything under `docs/observations/`  

If you finish early, stop and write `STATUS.md` (below). Do **not** start the stretch unless the primary is fully green.

---

## Stretch (optional, only if primary is green)

Pick **at most one**:

**A.** Hyperbolic state ↔ elements + one propagation check (`e > 1`).  

**B.** Minimal `ORBIT` DTO map: read the eight keys from an in-memory config tree (`data` config types) into the elements record with correct angle units — unit test with a hand-written snippet string, no install.

**C.** Precision note test: camera projection at large coordinates (e.g. \(10^{10}\) m offset) keeps relative vessel offset accurate in float32 within a documented bound (`docs/09` §1.1 regimes — use synthetic numbers only).

---

## When you finish

Create or update **`Periapsis/STATUS.md`** with:

1. What you implemented (paths).  
2. How to run tests.  
3. Any **doc gaps** you hit (section references into `docs/` only) — orchestrator will promote those to specs if needed.  
4. What you deliberately did not do.

Do not expand scope past this brief without a new `NEXT.md` from the orchestrator.

---

## Orchestrator note (for the human)

Hand the implementer:

1. Working directory = `Periapsis/`  
2. “Follow **NEXT.md** only.”  
3. No parent monorepo exploration.  

After they return `STATUS.md`, the orchestrator reviews gaps and writes the next `NEXT.md`.
