# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** Headless atmosphere + patch `needsMod` — **accepted** (`STATUS.md`; 94 data + 194 sim green).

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
| Headless thruster Isp/ṁ hardcoded | Read from demo PART `MODULE` |
| Staging only via unit API | Headless `--activate-stage-at <UT>` |
| Engine not in content | `demo-parts.cfg` carries thruster numbers |

Not this brief: stock µ, joints, shaders, full flowMode, residual `.mu`, Unity, `forbidsMod`, stock ModuleEngines fidelity.

---

## Already done (reuse)

| Area | Location |
|---|---|
| `SimpleThruster`, `PoweredPhysics`, `FlightSession` | `sim/Physics` |
| `Staging.ActivateStage` | `sim/Resources/Staging.cs` |
| Staged demo tanks (30 @1 + 50 @0) | `content/demo-parts.cfg` |
| Headless physics / burn / flow-mode / stage | `tools/Headless` |
| Part catalogue + nested nodes | `data/Parts`, config parse |

---

## Primary task A — thruster from PART MODULE **[required]**

Move Headless thruster constants into synthetic content.

### Content

In `content/demo-parts.cfg`, add a thruster module on an existing part (probe core or fuel tank — pick one):

```text
MODULE
{
  name = demo.engine
  // first-party keys only (not stock ModuleEngines*):
  resource = LiquidFuel
  isp = 250
  massFlow = 0.02
}
```

Document keys in `content/README.md`. Values should match today’s Headless defaults so existing burn mass-drop expectations stay close (Isp 250 s, ṁ 0.02 kg/s, resource LiquidFuel).

### Code

1. Parse first matching `MODULE` with `name = demo.engine` (or configurable name constant) from the **craft’s part definitions** (catalogue). If craft has multiple, use the **first in craft PART order** that has such a module.  
2. Build `SimpleThruster` from those fields.  
3. Headless: if `--physics` and a demo engine module is found, use it; if missing, fall back to today’s hardcoded constants **and** print a one-line stderr warning (or require module when using demo craft — prefer fallback + warning so probe mode still works).  
4. Optional CLI overrides (only if cheap): `--isp`, `--mass-flow` — not required.

**Tests:**

1. Catalogue / builder returns Isp=250, ṁ=0.02, resource LiquidFuel from committed `demo-parts.cfg`.  
2. Physics burn still decreases LiquidFuel (existing or updated smoke).  
3. Missing module → fallback thruster still works (unit test with parts file without MODULE).

---

## Primary task B — `--activate-stage-at` **[required]**

Wire `Staging.ActivateStage` into Headless physics (and rails-only if trivial; physics is enough).

| Flag | Meaning |
|---|---|
| `--activate-stage-at <UT>` | When sim UT reaches this value (once), call `ActivateStage` on the vessel inventory. |

Behaviour:

1. Compare against session UT **after** or **before** the step — document which; use a single fire (not every step after).  
2. Default `droppedDryMass = 0` unless you add `--stage-dry-drop` (optional).  
3. With demo craft at `CurrentStage = 1`, activating drops stage-1 tanks (30 units) and sets stage to 0.  
4. Print once on activate, e.g. `stage: 1 -> 0 tanks=N` (stderr fine).

**Tests:**

1. Unit/session test: start stage 1 with two tanks; after activate at UT threshold, only stage-0 tank remains.  
2. Optional: burn with StagePriority, activate mid-run, further drain uses remaining tank — nice but not required if (1) is solid.

Interaction with handoff: activating during coast should not break rails handoff; if awkward, document that `--activate-stage-at` implies or pairs with `--no-handoff` for the test path.

---

## Primary task C — docs **[required]**

1. `content/README.md` — `demo.engine` keys + stage-activate CLI.  
2. Root `README.md` — one example line with both features.  
3. Keep wet mass **5.9** unless content amounts change (they should not for this brief).

---

## Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 20 --dt 1 --physics --burn-seconds 5
# thruster numbers from demo.engine MODULE

dotnet run --project tools/Headless -- --steps 15 --dt 1 --physics --no-handoff --burn-seconds 10 --flow-mode StagePriority --activate-stage-at 5
# at UT≈5: stage drops; stage-1 tank gone
```

---

## Stretch (at most one)

**A.** `--isp` / `--mass-flow` CLI overrides.  
**B.** `forbidsMod` on `@PATCH`.  
**C.** Headless impulsive manoeuvre: `--dv-prograde <m/s>` at a UT (reuse existing burn helpers).

---

## Out of scope

- Stock `ModuleEngines` / thrust curves / atmosphere Isp  
- Full craft tree decouple as separate vessels  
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
