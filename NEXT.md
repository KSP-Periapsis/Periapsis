# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** dual-mode handoff + StagePriority + ActivateStage — **accepted** (`STATUS.md`; 90 data + 189 sim green).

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
| Headless physics is vacuum-only | Optional atmosphere + drag from demo body fields |
| Patch engine ignores mod gates | `needsMod` / present-mod set |
| Thruster constants only in Headless | Optional: thruster params from demo PART (stretch) |

Not this brief: stock µ, joints, shaders, full flowMode graph, residual `.mu`, Unity, full staging tree.

---

## Already done (reuse)

| Area | Location |
|---|---|
| `ExponentialAtmosphere`, `AeroProfile`, `PoweredPhysics` | `sim/Aero`, `sim/Physics` |
| Demo body 2: `atmRho0`, `atmScaleHeight`, `atmTop` | `content/demo-bodies.cfg` |
| Body catalogue → sim records | `sim/Config` / body map |
| `FlightSession` dual-mode + handoff | Headless already uses it |
| `@PATCH` set/insert/delete | `data/Patch` |

---

## Primary task A — Headless atmosphere **[required]**

Demo body **id=2** already has atmosphere keys. Wire them into physics mode.

1. When loading bodies, if the active body has atmosphere parameters, build `ExponentialAtmosphere` (existing helper).  
2. Headless flag:

| Flag | Meaning |
|---|---|
| `--atmosphere` | Enable atm + drag during `--physics` (requires body with atm fields). |
| (default) | Vacuum physics (current behaviour — keep tests stable). |

3. Need an `AeroProfile` for drag: fixed demo constants in Headless/README is fine for this brief, e.g. Cd·A product documented as synthetic.  
4. Low-altitude smoke: spawn with `--alt` well inside the atmosphere (e.g. 10_000 m or 20_000 m — pick one that is clearly &lt; `atmTop`), `--physics --atmosphere --no-handoff`, coast or short burn; speed/energy should differ from the same run **without** `--atmosphere` (unit test comparing two short coasts is enough).  
5. High altitude / vacuum: `--alt 200000 --atmosphere` should behave like vacuum (ρ ≈ 0); existing handoff tests stay valid.  
6. If `--atmosphere` is set but body has no atm fields → clear error message, non-zero exit (or skip with warning — prefer **error** so misuse is obvious).

**Tests:**

1. Body 2 builds a non-null atmosphere model from committed `demo-bodies.cfg`.  
2. Low-alt coast with atmosphere loses more speed (or has higher |a_drag|) than vacuum twin over the same steps.  
3. Default Headless paths (no `--atmosphere`) unchanged.

---

## Primary task B — patch `needsMod` **[required]**

Periapsis `@PATCH` is **not** ModuleManager. Add a small first-party gate:

```text
@PATCH
{
  id = demo-gate
  needsMod = SomeMod   // optional; may appear multiple times → all required (AND)
  // or: needsMod = ModA,ModB  — pick one syntax and document it

  EDIT { ... }
}
```

Requirements:

1. Parse `needsMod` on the `@PATCH` node (single value, repeated keys, or comma-list — **one** documented form).  
2. `PatchEngine.Apply(..., IReadOnlySet<string> presentMods)` (or equivalent overload):
   - If patch has no `needsMod` → apply as today.  
   - If any required mod is **missing** from `presentMods` → **skip** the whole patch (do not apply EDITs); record skipped id/reason on the result.  
   - If all present → apply.  
3. Default overload without mod set treats presentMods as empty (so gated patches skip) **or** as “no gating” — pick one, document it, test it. Prefer: **empty presentMods ⇒ gated patches skip** (safe default).  
4. Unit tests: apply with mod present → edit lands; without mod → document unchanged + skip recorded.

Optional: `forbidsMod` is **out of scope**.

---

## Primary task C — document + minimal demo patch fixture **[required]**

1. Update `data/README.md` (or patch section) with `needsMod` syntax.  
2. Add a tiny committed fixture under `content/` or `tests/.../fixtures/`:
   - base cfg + `@PATCH` with `needsMod` that changes one value  
   - tests load fixture text (no install path).  
3. README one-liner under Headless for `--atmosphere`.

---

## Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 15 --dt 1 --physics --no-handoff --atmosphere --alt 15000 --burn-seconds 0
dotnet run --project tools/Headless -- --steps 30 --dt 1 --physics --burn-seconds 5
```

---

## Stretch (at most one)

**A.** Headless `--activate-stage-at <UT>` during physics.  
**B.** Thruster Isp / ṁ / resource name from a PART `MODULE { name = demo.engine ... }` in `demo-parts.cfg` instead of Headless constants.  
**C.** `forbidsMod` opposite gate.

---

## Out of scope

- Stock atmosphere curves / body µ extract  
- Full MM compatibility  
- Unity / joints / shaders  
- Residual `.mu`  
- Crossfeed graph  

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
