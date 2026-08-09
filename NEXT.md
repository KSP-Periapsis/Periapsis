# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** demo craft + Headless spawn + minimal flowMode — **accepted** (`STATUS.md`; 90 data + 179 sim green).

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
| Demo craft is dry-only | PART `RESOURCE` blocks → tanks on spawn |
| Headless is rails-only | Optional `--physics` powered coast/burn path |
| End-to-end propellant | Fire thruster, mass drops, flowMode used |

Not this brief: stock µ extract, joints, shaders, full flowMode graph, residual `.mu`.

---

## Already done (reuse)

| Area | Location |
|---|---|
| `content/demo-parts.cfg`, `demo-craft.craft` | two parts, dry mass 5.5 |
| `ResourceInventory`, `ResourceFlowMode`, `SimpleThruster` | `sim/Resources`, `sim/Physics` |
| `PoweredPhysics.Step` | thruster + optional atm/aero |
| `CraftSpawn.ToCircularOrbit` | dry mass + rails vessel |
| `ResourceDefinition` catalogue | density from RESOURCE_DEFINITION |
| Headless demo craft default | `tools/Headless` |

---

## Primary task A — PART `RESOURCE` → tanks **[required]**

Extend the part catalogue (or a thin builder next to it) so a PART definition may carry zero or more:

```text
PART
{
  name = demo.fuelTank
  mass = 4.0
  RESOURCE
  {
    name = LiquidFuel
    amount = 100
    maxAmount = 100
    // optional:
    // flowMode = ALL_VESSEL
    // stage = 0
  }
}
```

Requirements:

1. Parse nested `RESOURCE` under each PART (config document already supports nested nodes).  
2. Map each resource to a `ResourceTank` (name, amount, maxAmount; optional stage / flowMode via existing parser).  
3. When spawning / assembling a craft:
   - **Dry mass** = sum of PART `mass` (unchanged).  
   - **Inventory tanks** = one tank per part-instance RESOURCE, in craft PART list order (instance order, then RESOURCE order within part).  
   - **Wet mass** = dry + Σ(amount × density). Density from a `ResourceDefinition` table; if unknown name, treat density as **1.0** and record a clear warning string (or test-visible list) — do not throw.  
4. Unit tests with committed demo content:
   - dry mass still 5.5  
   - after task B content update: wet mass > dry  
   - tank list non-empty when parts have RESOURCE  

Provide a small API, e.g. `CraftResourceBuilder.BuildInventory(craft, catalogue, densitites)` or extend `CraftSpawn` result with `ResourceInventory`. Prefer extending spawn result over a second parallel path.

---

## Primary task B — demo wet content **[required]**

Update synthetic content (still not stock numbers):

1. `content/demo-parts.cfg` — give `demo.fuelTank` at least one `RESOURCE` (e.g. `LiquidFuel` amount/max 80).  
2. Optionally add a second tank resource or a tiny amount on the core for multi-tank drain tests — not required.  
3. Commit a minimal `content/demo-resources.cfg` **or** embed `RESOURCE_DEFINITION { name = LiquidFuel density = 0.005 }` in the parts file / bodies file so density is not magic-only in code. Prefer an explicit definition file loaded by tests and Headless.  
4. Update `content/README.md`.

---

## Primary task C — Headless `--physics` burn **[required]**

Extend Headless so a short powered run works without Unity:

```text
dotnet run --project tools/Headless -- --steps 20 --dt 1 --physics --burn-seconds 5
# uses demo craft + tanks when present

dotnet run --project tools/Headless -- --craft content/demo-craft.craft --parts content/demo-parts.cfg --bodies content/demo-bodies.cfg --body 2 --alt 200000 --physics --burn-seconds 5 --steps 20 --dt 1
```

Behaviour:

| Flag | Meaning |
|---|---|
| `--physics` | After spawn, advance with `PoweredPhysics` (point-mass) instead of pure rails. Atmosphere **off** for this brief (vacuum). |
| `--burn-seconds N` | Fire thruster for the first N seconds of sim time (default 0 = coast in physics mode). |
| thruster | Fixed local `SimpleThruster` constants in Headless (Isp, ṁ, resource name matching demo tank). Document values in README. |

Print once at start: dry/wet mass (or total mass + propellant).  
Print each sample line: UT, mass (or propellant remaining), situation or speed — enough to see mass drop while burning.

**Tests:**

1. Inventory builder: demo craft wet mass matches hand calculation.  
2. Physics smoke: load committed content, `--physics --burn-seconds 2`, advance ≥2 s, propellant amount strictly decreases, no throw.  
3. Default rails path (no `--physics`) still green / existing Headless tests still pass.

---

## Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 10 --dt 1 --physics --burn-seconds 5
```

Document exact CLI in README if flag names differ slightly.

---

## Stretch (at most one)

**A.** `--flow-mode StagePriority` + two staged tanks in demo content; burn drains stage-1 first.  
**B.** Patch `needsMod` gate.  
**C.** After burn, hand off to rails via existing dual-mode helper if one exists; else skip.

---

## Out of scope

- Atmosphere on during Headless physics (keep vacuum for this brief)  
- Full stock flowMode graph  
- Unity / joints / shaders  
- Stock body µ extract  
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
