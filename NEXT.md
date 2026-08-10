# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** F1 surface / pad spawn — **accepted** (`STATUS.md`; 98 data + 238 sim green).

**Direction:** **Sandbox = free flight** (`SANDBOX.md`). No missions, scenarios, career, science.  
This brief is **F2: rails time warp**.

**Unity:** deferred.  
**No stretch goals** — required tasks only.

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, `content/`, `SANDBOX.md`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths. Do not write under a game install.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. Demo content stays **synthetic** (not stock).
7. Keep **all existing tests green**.
8. Prefer small commits. No Unity.
9. **Do not** add missions, scenarios, career, or science.

---

## Gaps this brief targets

| Gap | Deliverable |
|---|---|
| Headless only steps at real-time `dt` | Operator **warp** multiplies rails step size |
| Long coasts awkward | Warp on rails free-play without physics substeps |
| Warp rate invisible | Print `warp=` on samples / once at start |

---

## Already done (reuse)

| Area | Location |
|---|---|
| `World` multi-vessel rails advance | shared UT |
| `RailsPropagator` / vessel step | Kepler advance by Δt |
| Headless `--steps` / `--dt` | wall-loop of equal steps |
| SOI re-select on rails step | keep correct under large Δt |

---

## Primary task A — warp factor API **[required]**

Free-play control: sim-time advanced per Headless step becomes `dt * warp`.

1. Add a clear helper or policy (e.g. `effectiveDt = dt * warpRate`) used by rails advance paths Headless already calls.  
2. **Warp applies to rails only** this brief.  
3. Allowed warp rates: positive integers or doubles ≥ 1 (document). Reject `warp < 1` or `warp <= 0` with a clear error. Cap max if you want (e.g. 1e6) to avoid overflow — document.  
4. Default warp = **1** (unchanged behaviour).

**Tests:**

1. Same orbit, warp=1 vs warp=10, one step with dt=1 → UT advances 1 vs 10.  
2. True anomaly / phase advances more with higher warp for equal step count (or SMA stable on circular coast).  
3. warp=0 or negative → error.

---

## Primary task B — Headless `--warp` **[required]**

```text
dotnet run --project tools/Headless -- --steps 10 --dt 1 --warp 100
dotnet run --project tools/Headless -- --steps 10 --dt 1 --warp 1
```

| Flag | Meaning |
|---|---|
| `--warp <rate>` | Multiply rails step duration by rate (default **1**). |

Rules:

1. **`--physics` + `--warp` with rate ≠ 1 → error** this brief (no physics warp / no mixed policy). Rate 1 with physics is fine (no-op).  
2. Works with multi-vessel rails (`--target-alt`): both vessels advance under shared UT with effective dt.  
3. Works with `--load` rails resume.  
4. stderr once: `warp: rate=…` when rate ≠ 1 (or always — document).  
5. Sample lines include `warp=` when rate ≠ 1 (optional always).  
6. Impulsive `--dv-at` / `--activate-stage-at` / undock-at use **sim UT** (already); large warp may skip past thresholds in one step — apply “once when UT ≥ threshold” still holds (may fire at first step after crossing). Document that coarse warp can jump past a UT gate in one step.

**Tests:**

1. Headless/session: 10 steps, dt=1, warp=60 → UT increased by ~600 s from start.  
2. `--physics --warp 10` → error.  
3. Default no `--warp`: UT += steps*dt as today.

---

## Primary task C — docs + roadmap **[required]**

1. README / content README: free-play warp example; rails-only.  
2. `SANDBOX.md`: mark **F2** done when finished.  
3. Remind: warp is operator free-play control, not a mission time mechanic.

---

## Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 10 --dt 1 --warp 100
dotnet run --project tools/Headless -- --steps 5 --dt 1 --alt 200000 --target-alt 200000 --target-phase-deg 30 --warp 50
```

---

## Out of scope

- Physics-mode warp / adaptive integrators  
- Stock warp altitude limits / rails-only altitude gates  
- Missions / scenarios / career / science  
- F3 decouple vessel, F4 moon free-flight, F5 session status block  
- Unity, stock µ, joints  

---

## When finished

Update **`STATUS.md`**. Update **`SANDBOX.md`** F2 row. Stop for a new `NEXT.md`.

---

## Human hand-off

```text
Working directory: Periapsis repo root
Instruction: Follow NEXT.md only. Sandbox = free flight (SANDBOX.md); no missions/scenarios.
git log -1 --oneline
```
