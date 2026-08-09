# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** demo content + OBJ + mu-mesh CLI — **accepted** (`STATUS.md`; 90 data + 163 sim green).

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
| Headless only hardcodes a probe vessel | Demo craft + parts in `content/` |
| `flowMode` open | **Minimal** local policies (not full stock graph) |
| End-to-end content path | Headless can spawn demo craft on demo body |

Not this brief: stock µ extract, joints, shaders, residual `.mu`.

---

## Already done (reuse)

| Area | Location |
|---|---|
| `content/demo-bodies.cfg` | demo system |
| CraftDocument, PartCatalogue, CraftSpawn | `data/`, `sim/Vessel` |
| ResourceInventory, SimpleThruster, list-order drain | `sim/Resources` |
| Headless | `tools/Headless` |

---

## Primary task A — demo craft + parts **[required]**

Add committed text under `content/`:

```text
content/
  demo-bodies.cfg          # already exists
  demo-parts.cfg           # one or more PART { name=... mass=... }
  demo-craft.craft         # header + PART instances using those names
  README.md                # update
```

Requirements:

1. At least **two** part definitions with different masses.  
2. Craft uses both parts (with `pos` offsets so CoM is interesting).  
3. `link` lines valid between instances.  
4. Unit tests: catalogue loads parts file; craft parses; dry mass = sum of masses; `CraftAssembly` CoM not at origin if positions differ.

---

## Primary task B — Headless craft spawn **[required]**

Extend Headless:

```text
dotnet run --project tools/Headless -- --steps 5 --dt 1
# default: may keep probe OR prefer demo craft if files found

dotnet run --project tools/Headless -- --craft content/demo-craft.craft --parts content/demo-parts.cfg --bodies content/demo-bodies.cfg --body <id> --alt 200000 --steps 5
```

- Spawn via `CraftSpawn.ToCircularOrbit` (+ `useAssemblyCom: true` recommended).  
- Print mass once at start if inventory present.  
- Fail with clear message if files missing.

**Test:** automated smoke that loads committed content paths (relative to repo) and advances ≥1 step without throw.

---

## Primary task C — minimal `flowMode` **[required]**

This is a **design subset**, not stock-complete algorithms (`docs/09` Q4 remains open for full fidelity).

Extend resource drain API:

| Mode | Behaviour |
|---|---|
| `NoFlow` | Tank cannot supply thrusters (skip). |
| `AllVessel` | Any tank with matching resource name, **list order**. |
| `StagePriority` | Prefer tanks whose `Stage` equals vessel `CurrentStage` (new optional int on tank + vessel); then lower stages; then list order. Document exact priority. |

`SimpleThruster` / powered burn selects tanks using a mode enum (default = current list-order = AllVessel).

**Tests:**

1. `NoFlow` tank never drains when firing.  
2. `AllVessel` drains first matching tank in list.  
3. `StagePriority`: stage-1 tank preferred over stage-0 when current stage is 1.  
4. Prior thruster tests still pass with default mode.

Optional: parse `flowMode` string from a resource definition snippet (`NO_FLOW`, `ALL_VESSEL`, `STAGE_PRIORITY_FLOW`) mapping to the enum — map unknown → AllVessel + warn.

---

## Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 5 --dt 1 --craft content/demo-craft.craft --parts content/demo-parts.cfg
```

(Adjust flags to match your CLI; document in README.)

---

## Stretch (at most one)

**A.** Headless `--physics` short burn with demo tank + atmosphere off.  
**B.** OBJ export of a repo fixture `.mu` if you add a tiny committed binary (avoid large binaries; skip if unsure).  
**C.** `needsMod` on patches.

---

## Out of scope

- Full stock `flowMode` stack/search graph  
- Unity  
- Stock body extract  
- Jointed craft  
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
