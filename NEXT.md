# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** Headless `--hohmann-to-alt` — **accepted** (`STATUS.md`; 94 data + 208 sim green).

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
| Headless is single-vessel only | Second rails vessel in the same World |
| Multi-vessel World unused on CLI | Relative range / phase print each sample |
| Dock API unused on CLI | Optional proximity dock attempt |

Not this brief: stock µ, automatic rendezvous guidance, Unity, joints, finite-burn, `forbidsMod`, full save UI.

---

## Already done (reuse)

| Area | Location |
|---|---|
| `World.AddVessel`, `TryDock`, `FindDockablePairs` | `sim/World` |
| `DockingProximity` | sim docking helpers |
| Relative phase / Hohmann wait | `HohmannPhase` (optional; print-only is enough) |
| Craft spawn circular | `CraftSpawn` |
| Headless single craft session | `tools/Headless` |

---

## Primary task A — second vessel **[required]**

Add Headless support for a **target** vessel on the same demo body (rails).

Suggested CLI:

```text
dotnet run --project tools/Headless -- --steps 20 --dt 10 --target-alt 400000 --target-phase-deg 30
```

| Flag | Meaning |
|---|---|
| `--target-alt <m>` | If set, spawn a **second** circular vessel at this altitude (same body as primary). |
| `--target-phase-deg <deg>` | True-anomaly / mean-anomaly offset of target vs primary at spawn (default **0**). Document which anomaly you use. |

Rules:

1. Primary vessel remains the existing demo craft / probe path (`--craft`, `--alt`, etc.).  
2. Target may be a lightweight probe (no craft file required) — name it e.g. `Target`.  
3. Both vessels live in one `World`; `--steps` advance **shared UT** (already World behaviour).  
4. Incompatible with `--physics` for this brief → **error** if `--target-alt` + `--physics` (keep multi-vessel rails-only).  
5. Hohmann / impulsive Δv on the **primary only** still allowed when target present (target coasts). Document that burns do not retarget automatically.

**Tests:**

1. With `--target-alt`, World has **2** vessels after create.  
2. Different `--target-phase-deg` → different relative angle or separation vs phase 0 (assert distance or phase metric).  
3. Existing single-vessel tests unchanged (no `--target-alt` ⇒ 1 vessel).

---

## Primary task B — relative print **[required]**

When a target exists, each sample line (or a dedicated stderr/stdout channel — document) includes:

- distance between primary and target (m)  
- optional: relative speed (m/s)  
- optional: phase angle (deg)

Minimum: **distance** every `--every` sample.

Print once at start: `vessels: 2 primary=… target=…`.

**Test:** distance is finite, ≥ 0; after spawn with large phase offset at same altitude, distance is clearly &gt; 0.

---

## Primary task C — optional dock attempt **[required]**

| Flag | Meaning |
|---|---|
| `--try-dock` | After each step (or once when in range), call `World.TryDock` / proximity with documented max distance & rel speed. |
| `--dock-distance <m>` | Override max distance (pick a default generous for co-located tests, e.g. 100 or 1000 — document). |

Rules:

1. Default without `--try-dock`: never dock.  
2. On success: stderr `dock: ok` once; vessel count becomes 1 (or whatever World does today).  
3. On fail: do not spam every step — either silent or print once at end `dock: not in range`. Prefer **print once when success**; failures stay quiet unless `--try-dock` and you want a final status line.  
4. Unit test: two vessels spawned nearly co-located (same alt, phase 0, or after manual placement helper) with loose thresholds → `TryDock` succeeds.  
   - If same circular state is exactly coincident, that is fine for the test.  
   - Headless CLI smoke optional.

---

## Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 15 --dt 10 --alt 200000 --target-alt 200000 --target-phase-deg 45
# two vessels; distance samples non-zero

dotnet run --project tools/Headless -- --steps 5 --dt 1 --alt 200000 --target-alt 200000 --target-phase-deg 0 --try-dock --dock-distance 1000
# may dock if co-located within threshold
```

---

## Stretch (at most one)

**A.** `--hohmann-to-alt` while target present: print range before/after.  
**B.** `forbidsMod` on `@PATCH`.  
**C.** Headless partial FLIGHTSTATE write of both vessels to a temp path.

---

## Out of scope

- Automated rendezvous / chase burns  
- RCS / soft dock physics  
- Unity  
- Stock body µ  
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
