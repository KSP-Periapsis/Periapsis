# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** `forbidsMod` + Headless thermal — **accepted** (`STATUS.md`; 98 data + 231 sim green).

**Direction:** **Sandbox = free flight** (see `SANDBOX.md`).  
No missions, no scenario files, no career, no science.  
This brief is **F1: surface / pad spawn**.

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
9. **Do not** add scenario packs, mission defs, contracts, science, or career systems.

---

## Gaps this brief targets

| Gap | Deliverable |
|---|---|
| Spawn is circular-orbit only | Surface / pad spawn for free-play |
| Physics ascent has no ground start on CLI | Headless surface start + short loft path |
| “Landed” situation unused | Classify / print surface sit when appropriate |

---

## Already done (reuse)

| Area | Location |
|---|---|
| `CraftSpawn.ToCircularOrbit` | orbit free-play start |
| `PoweredPhysics`, atmosphere, thruster MODULE | ascent building blocks |
| Demo body 2: R, atm fields | `content/demo-bodies.cfg` |
| Situation classifier (ellipse/escape) | extend or sibling for surface |
| Headless flags | `tools/Headless` |

---

## Primary task A — surface spawn API **[required]**

Add a free-play spawn helper (name up to you), e.g. `CraftSpawn.ToSurface` / `ToPad`:

1. Place vessel at (or slightly above) body surface on the dominant body.  
2. **Default:** non-rotating body frame for this brief — fixed surface point in the body-centred inertial frame used elsewhere (document: “toy pad,” no planetary rotation unless already trivial).  
3. Velocity: **near zero** relative to body centre for a static pad (or body-surface rest if you already have spin — default static is fine).  
4. Return same shape as circular spawn where possible: vessel + inventory + dry/wet mass + warnings.  
5. Reject unknown body / missing radius clearly.

**Altitude flag semantics:**

| Mode | Meaning |
|---|---|
| Surface spawn | Height above surface ≈ 0 (or small pad clearance, e.g. 1–10 m — document). |
| Existing `--alt` | Unchanged: circular orbit altitude when **not** in surface mode. |

**Tests:**

1. Surface spawn: radial distance ≈ body.Radius (+ clearance); speed ≈ 0.  
2. Wet demo craft still builds inventory.  
3. Circular `--alt` path still green.

---

## Primary task B — Headless free-play surface start **[required]**

```text
dotnet run --project tools/Headless -- --surface --physics --no-handoff --atmosphere --burn-seconds 30 --steps 40 --dt 1
dotnet run --project tools/Headless -- --surface --steps 5 --dt 1
# rails on surface: allowed but mostly static; do not error
```

| Flag | Meaning |
|---|---|
| `--surface` | Spawn on pad/surface instead of circular orbit. Ignores `--alt` for spawn radius (or treat `--alt` as clearance only — document one rule). |

Rules:

1. Default remains **circular orbit** (no `--surface`) — free-play orbit start unchanged.  
2. `--surface` + `--hohmann-to-alt` / non-zero `--dv-*` → **error** (surface is not a circular departure for those helpers) **or** allow dv after user lifts (prefer **error** for clarity this brief).  
3. `--surface` + `--target-alt` → error (multi-vessel target is orbit-only this brief).  
4. With `--physics --atmosphere --burn-seconds > 0`, thruster may loft; do not require orbit insertion success — only no throw and altitude can increase when burning “up.”  
5. Thrust direction on surface: document **radial-out / “up”** while surface-launched physics burn (not prograde-of-zero-velocity). Reuse or extend thruster direction selection.

**Tests:**

1. `--surface` session creates vessel with r ≈ R.  
2. Physics + atmosphere + burn: radius after burn ≥ radius at t=0 (loft smoke).  
3. `--surface --hohmann-to-alt 400000` → error.  
4. Default orbit spawn tests unchanged.

---

## Primary task C — situation / print **[required]**

1. When on/near surface (e.g. alt &lt; small threshold and low speed), sample lines or stderr should show a clear sit token such as `Landed` / `Surface` (pick one; document).  
2. Existing `BoundEllipse` / `Escaping` remain for orbit.  
3. README: free-play surface example; state that this is **not** a mission — just a spawn mode.

---

## Primary task D — roadmap touch **[required]**

Update `SANDBOX.md`: mark **F1** done when finished.

---

## Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --surface --steps 5 --dt 1
dotnet run --project tools/Headless -- --surface --physics --no-handoff --atmosphere --burn-seconds 20 --steps 25 --dt 1
```

---

## Out of scope

- Scenario/mission/career/science systems (**never** for sandbox track)  
- Planetary rotation / launch sites catalogue  
- Autopilot gravity turn  
- F2 time warp, F3 decouple vessel, F4 moon free-flight (later briefs)  
- Unity, stock µ, joints  

---

## When finished

Update **`STATUS.md`**. Update **`SANDBOX.md`** F1 row. Stop for a new `NEXT.md`.

---

## Human hand-off

```text
Working directory: Periapsis repo root
Instruction: Follow NEXT.md only. Sandbox = free flight (SANDBOX.md); no missions/scenarios.
git log -1 --oneline
```
