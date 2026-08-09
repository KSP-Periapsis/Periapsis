# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** PART RESOURCE → inventory + Headless physics burn — **accepted** (`STATUS.md`; 90 data + 182 sim green).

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
| Headless physics never returns to rails | Wire existing dual-mode handoff after burn/coast |
| StagePriority only unit-tested | Staged demo tanks + Headless / API path that drains stage-1 first |
| FlightSession underused | Prefer it (or equivalent) over ad-hoc Headless loops |

Not this brief: stock µ, joints, shaders, full flowMode graph, residual `.mu`, Unity, `needsMod`.

---

## Already done (reuse)

| Area | Location |
|---|---|
| Wet craft spawn + tanks | `CraftResourceBuilder`, `CraftSpawn` |
| `ResourceFlowMode.StagePriority` + `CurrentStage` | `sim/Resources` |
| `FlightSession`, `HandoffPolicy`, `PhysicsState.ToRails` | `sim/Physics` |
| Headless `--physics` / `--burn-seconds` | `tools/Headless` |
| Demo wet craft (5.9 kg) | `content/demo-*` |

---

## Primary task A — dual-mode handoff in Headless **[required]**

Headless physics mode today burns then coasts forever in RK4. Close the loop with code that **already exists**:

1. After burn ends (sim time ≥ `--burn-seconds`), keep stepping in physics **or** attempt rails handoff.  
2. Use `FlightSession.TryHandoffToRails` (or the same criteria as `HandoffPolicy`) when extra acceleration is ~0 (vacuum coast, thruster off).  
3. Once on rails, further steps use Kepler / `RailsVessel` (or `FlightSession` rails branch) — not RK4.  
4. Print mode once on transition, e.g. `mode: physics` → `mode: rails` (stderr or stdout; document which).

CLI (keep existing flags; add only if needed):

```text
dotnet run --project tools/Headless -- --steps 30 --dt 1 --physics --burn-seconds 5
# first 5 s: physics + thrust; then coast; handoff to rails when policy allows
```

Optional flag (only if it simplifies tests):

| Flag | Meaning |
|---|---|
| `--no-handoff` | Stay in physics for the whole run (regression / debug). Default = handoff enabled when `--physics`. |

**Tests:**

1. Physics burn then coast: after handoff, vessel is on rails; subsequent steps do not require thruster; no throw.  
2. During burn (or with thruster accel above threshold), handoff is **denied** if you expose `TryHandoff` directly — cover via unit test on `FlightSession` / policy if not already covered.  
3. Existing rails-only and physics-burn mass-drop tests still pass.

---

## Primary task B — staged tanks + StagePriority path **[required]**

Make StagePriority visible outside pure unit tests.

### Content

Extend synthetic demo (still not stock):

1. Split propellant across **two** tanks with different `stage` values, e.g.:
   - stage **1** tank: 30 units LiquidFuel  
   - stage **0** tank: 50 units LiquidFuel  
   (total still 80 units → same wet mass 5.9 if density 0.005)  
2. Ways that work: second `RESOURCE` on `demo.fuelTank`, or a third PART + craft link, or instance-level RESOURCE on the craft. Prefer the smallest edit that yields two tanks with `stage` 1 and 0.  
3. Document stage meaning in `content/README.md`.

### API / Headless

1. Spawn inventory with `CurrentStage = 1` by default for this demo (or set via flag).  
2. Drain / thruster path uses **`StagePriority`** when requested:
   - Headless: `--flow-mode StagePriority` (accept also `STAGE_PRIORITY_FLOW`)  
   - Default may remain `AllVessel` so old tests keep mass-drop behaviour stable — **or** switch demo default to StagePriority if you update tests accordingly. Document the choice.  
3. While `CurrentStage == 1` and firing, **stage-1 tank drains before stage-0**.

**Tests:**

1. Build demo inventory: two LiquidFuel tanks, stages 1 and 0, amounts 30 and 50 (or your chosen split).  
2. `Drain` / thruster with `StagePriority` and `CurrentStage = 1`: stage-1 amount decreases first; stage-0 untouched until stage-1 empty (or until stage changes).  
3. Optional Headless smoke: `--physics --burn-seconds 2 --flow-mode StagePriority` with committed content; assert stage-1 prop decreased (unit test calling the same session builder is enough — no need to scrape CLI stdout if awkward).

---

## Primary task C — optional stage drop hook **[required, minimal]**

Expose one staging bookkeeping step usable by tests (Headless flag optional):

- Given inventory + current stage, **jettison** tanks belonging to stages **>** new stage (or == old stage — pick one rule and document it) and drop a documented dry mass, then set `CurrentStage` lower.  
- Reuse `ResourceInventory.Jettison` + `WithCurrentStage`.  
- **Do not** implement full craft tree split / decoupler modules.

Suggested rule (design subset):

```text
ActivateStage(inv, droppedDryMass):
  newStage = CurrentStage - 1  (if CurrentStage > 0)
  remove tanks with Stage > newStage   # e.g. drop stage-1 tanks when going 1 → 0
  inv = inv.Jettison(droppedDryMass, those indices).WithCurrentStage(newStage)
```

**Test:** start CurrentStage=1 with stage-1 and stage-0 tanks; after activate, only stage-0 tanks remain; dry mass reduced by the jettison amount you chose (can be 0.0 dry drop if you only remove empty tanks — still test tank removal).

Headless `--activate-stage-at T` is **stretch** (see below), not required if unit tests cover the helper.

---

## Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 30 --dt 1 --physics --burn-seconds 5
# expect: mass drop while burning, then mode: rails (or equivalent) while coasting
dotnet run --project tools/Headless -- --steps 10 --dt 1 --physics --burn-seconds 3 --flow-mode StagePriority
```

---

## Stretch (at most one)

**A.** Headless `--activate-stage-at <UT>` during physics burn.  
**B.** Patch `needsMod` gate.  
**C.** Atmosphere on during Headless physics when demo body has scale height (use existing atm helpers).

---

## Out of scope

- Full stock flowMode / crossfeed graph  
- Jointed craft / decoupler PART modules as physics bodies  
- Unity  
- Stock body µ  
- Residual `.mu`  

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
