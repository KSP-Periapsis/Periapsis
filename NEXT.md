# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** F2 rails time warp — **accepted** (`STATUS.md`; 98 data + 245 sim green).

**Direction:** **Sandbox = free flight** (`SANDBOX.md`). No missions, scenarios, career, science.  
This brief is **F3: decouple → new free vessel** (no prior dock required).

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
| Headless undock requires prior dock this session | Free-play **decouple** without docking first |
| Staging only drops tanks on one vessel | Optional: stage drop + split debris vessel |
| Debris not a first-class free vessel on CLI | New vessel in World, range print works |

---

## Already done (reuse)

| Area | Location |
|---|---|
| `World.Undock` | already splits inventory/orbit **without** requiring a prior dock |
| Headless `--try-undock` | gated on prior dock — keep that behaviour |
| `Staging.ActivateStage` | tank jettison bookkeeping |
| Multi-vessel range print | when ≥2 vessels |
| Demo staged tanks | stage 1 = 30, stage 0 = 50 units |

---

## Primary task A — free-play decouple API clarity **[required]**

1. Ensure a single free-play entry point for “split primary into two vessels” that does **not** require a prior dock.  
   - Prefer calling existing `World.Undock` (it already allows this), or a thin alias `World.Decouple` → same implementation with a debris-oriented default name suffix (`-debris` / `-stage`).  
2. Document: bookkeeping split only — not joint physics or decoupler Δv.  
3. If dry mass cannot split (fraction leaves a side ≤ 0), fail with a clear reason (already true for Undock).

**Tests:**

1. Single vessel World → Decouple/Undock → **2** vessels; both have finite orbits.  
2. No dock was ever called.  
3. Inventory mass: primary + debris ≈ original (within tolerance) when inventory present.

---

## Primary task B — Headless `--decouple-at` **[required]**

```text
dotnet run --project tools/Headless -- --steps 10 --dt 1 --decouple-at 3
dotnet run --project tools/Headless -- --steps 10 --dt 1 --decouple-at 0 --decouple-fraction 0.4 --decouple-sep 20
```

| Flag | Meaning |
|---|---|
| `--decouple-at <UT>` | Once when sim UT ≥ value, decouple primary (index 0) into a new free vessel. |
| `--decouple-fraction` | Mass fraction to the **new** vessel (default same as undock, e.g. 0.5). |
| `--decouple-sep` | Separation metres (default e.g. 10). |

Rules:

1. **Does not** require prior dock (unlike `--try-undock`).  
2. Fires **once**.  
3. stderr: `decouple: ok newIndex=… vessels=N`.  
4. After decouple, sample lines with two vessels should include `range=` (existing multi-vessel path).  
5. Compatible with rails free-play; with `--physics`: either support via World after handoff or **error if physics mode** — prefer **allow on rails path only** for this brief: if session is pure physics without World multi-vessel, document error `--decouple-at requires rails World session` OR implement on World-backed rails (Headless already uses World for rails). Match whatever Headless uses for dock today.  
6. Keep `--try-undock` behaviour unchanged (still needs prior dock).

**Tests:**

1. Orbit demo craft, `--decouple-at 0` or small UT → vessel count 2; no dock flags.  
2. `--try-undock` without dock still skips as today.  
3. After decouple, range is finite ≥ 0.

---

## Primary task C — optional stage-aware debris **[required, minimal]**

When decouple runs and inventory has tanks with `Stage > CurrentStage` after a conceptual stage drop, prefer putting **those** tanks on the debris vessel if easy; otherwise plain fraction split is enough.

Minimum acceptable: fraction split only + docs saying stage-aware tank assignment is not required beyond `Staging.ActivateStage` on the primary if you also call it.

**Do this much at least:**

- If `--decouple-at` fires, optionally call `Staging.ActivateStage` on primary **or** leave staging alone — pick one and document.  
- Prefer: **decouple only** (no auto ActivateStage) so operators can `--activate-stage-at` separately.

No extra flags required beyond A/B.

---

## Primary task D — docs + roadmap **[required]**

1. README: free-play decouple example (not a mission).  
2. Contrast `--decouple-at` vs `--try-undock`.  
3. `SANDBOX.md`: mark **F3** done when finished.

---

## Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 8 --dt 1 --decouple-at 2 --decouple-sep 15
# vessels become 2; range= on later samples
```

---

## Out of scope

- Jointed decoupler impulse / physics separation burn  
- Missions / scenarios / career / science  
- F4 moon free-flight, F5 session status block  
- Changing `--try-undock` semantics beyond keeping prior-dock gate  
- Unity, stock µ, full craft tree split by part graph  

---

## When finished

Update **`STATUS.md`**. Update **`SANDBOX.md`** F3 row. Stop for a new `NEXT.md`.

---

## Human hand-off

```text
Working directory: Periapsis repo root
Instruction: Follow NEXT.md only. Sandbox = free flight (SANDBOX.md); no missions/scenarios.
git log -1 --oneline
```
