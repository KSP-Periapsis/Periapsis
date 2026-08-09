# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** Headless impulsive Δv — **accepted** (`STATUS.md`; 94 data + 204 sim green).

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
| Hohmann planner only in unit tests | Headless `--hohmann-to-alt` (or radius) |
| Two-burn transfer not on CLI | Plan + execute both nodes on rails |
| No transfer summary print | stderr plan (Δv1, Δv2, transfer time) |

Not this brief: stock µ, phase-wait targeting another vessel, multi-vessel Headless, Unity, finite burn, `forbidsMod`.

---

## Already done (reuse)

| Area | Location |
|---|---|
| `HohmannPlanner`, `HohmannTransfer` | `sim/Vessel`, `sim/Orbit` |
| `RailsPropagator.ExecuteManoeuvre` | two-node execute already used by planner |
| Impulsive Δv Headless path | `--dv-*`, rails-only policy |
| Demo circular spawn | `CraftSpawn.ToCircularOrbit` |
| `ReplaceVessel` | `World` |

---

## Primary task A — `--hohmann-to-alt` **[required]**

Circular-to-circular Hohmann on the **active body**, rails only.

```text
dotnet run --project tools/Headless -- --steps 5 --dt 1 --hohmann-to-alt 400000
# from default --alt 200000 circular → target circular altitude 400 km (same body)
```

| Flag | Meaning |
|---|---|
| `--hohmann-to-alt <m>` | Target **altitude** above body surface for final circular orbit (same units as `--alt`). |

Rules:

1. **Rails only.** If combined with `--physics` → clear error (same family as impulsive Δv).  
2. Mutually exclusive with non-zero `--dv-prograde/normal/radial` → error if both requested (avoid double burns).  
3. Use existing `HohmannPlanner` (or equivalent) from **current** circular-ish orbit.  
   - If current orbit is not near-circular, either error clearly or document that planner assumes circular departure — prefer **error** if eccentricity above a small threshold (e.g. 1e-3) unless planner already handles it.  
4. Execute **both** burns (departure + circularisation) via existing manoeuvre execute helpers.  
5. After both burns, vessel should be near-circular at target radius ≈ `body.Radius + hohmann-to-alt`.  
6. `--steps` after the transfer continue on the new rails orbit (UT advanced through burns as the propagator does today).

**Target radius:** `r2 = body.Radius + hohmann-to-alt`. Reject `hohmann-to-alt < 0` or `r2` outside SOI / below surface with a clear error.

**Tests:**

1. Demo body 2, alt 200 km → `--hohmann-to-alt 400000`: after execute, SMA ≈ R+400 km within a tight tolerance; eccentricity small.  
2. `--hohmann-to-alt` + `--physics` → error.  
3. `--hohmann-to-alt` + `--dv-prograde 1` → error.  
4. Existing impulsive Δv tests still pass.

---

## Primary task B — plan summary print **[required]**

On successful plan/execute, print once to stderr (document format):

```text
hohmann: r1=… r2=… dv1=… dv2=… dt=… 
orbit: UT=… sma=… e=… sit=…
```

Use invariant culture numbers. Reuse the impulsive orbit snapshot style if convenient.

---

## Primary task C — docs **[required]**

1. Root `README.md` example.  
2. Headless help / `content/README.md` flag note.  
3. Units: altitude metres, Δv m/s, time seconds.

---

## Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 10 --dt 1 --alt 200000 --hohmann-to-alt 400000
```

Expect: hohmann summary on stderr; final SMA near body radius + 400 km; `sit=BoundEllipse`.

---

## Stretch (at most one)

**A.** `--hohmann-to-radius <m>` absolute radius alternative.  
**B.** Phase-wait: `--hohmann-to-alt` + wait for a lead angle (needs second vessel — skip unless already easy).  
**C.** `forbidsMod` on `@PATCH`.

---

## Out of scope

- Bi-elliptic / plane change  
- Finite-burn Hohmann  
- Multi-vessel rendezvous UI  
- Unity / stock body µ  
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
