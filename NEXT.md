# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** `forbidsMod` + Headless thermal — **accepted** (`STATUS.md`; 98 data + 231 sim green).

**Direction:** **Sandbox mode first** — see `SANDBOX.md`. This brief is **S1: scenario pack + `--scenario`**.

**Unity:** deferred.  
**No stretch goals** — required tasks only.

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, `content/`, `SANDBOX.md`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths. Do not write under a game install.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. Demo / sandbox content stays **synthetic** (not stock).
7. Keep **all existing tests green**.
8. Prefer small commits. No Unity.

---

## Gaps this brief targets

| Gap | Deliverable |
|---|---|
| Headless needs long flag lines for demos | Named `--scenario` entry points |
| No sandbox content layout | `content/sandbox/` scenario defs |
| Hard to CI-demo the stack | 3 committed scenarios + tests |

---

## Already done (reuse)

| Area | Location |
|---|---|
| Demo bodies/parts/craft/resources | `content/demo-*` |
| Headless flags (physics, burn, dv, hohmann, target, dock, save, …) | `tools/Headless` |
| Wet spawn, thruster MODULE, World | sim + data |
| `SANDBOX.md` roadmap | repo root |

---

## Primary task A — scenario file format **[required]**

Add committed sandbox scenarios under:

```text
content/sandbox/
  README.md
  leo-coast.scenario.cfg
  hohmann-raise.scenario.cfg
  dock-coplanar.scenario.cfg
```

**Format (first-party, config-shaped — not stock):** one top-level node, e.g.

```text
SANDBOX_SCENARIO
{
  id = leo-coast
  title = LEO coast
  // body + primary spawn
  body = 2
  alt = 200000
  // optional craft (default: demo craft paths relative to content/)
  craft = demo-craft.craft
  parts = demo-parts.cfg
  resources = demo-resources.cfg
  bodies = demo-bodies.cfg
  // run profile
  steps = 20
  dt = 1
  every = 5
  mode = rails          // rails | physics
  // optional physics/burn (ignored unless mode=physics)
  burnSeconds = 0
  atmosphere = false
  thermal = false
  // optional target vessel
  // targetAlt = 200000
  // targetPhaseDeg = 0
  // optional actions
  // hohmannToAlt = 400000
  // dvPrograde = 0
  // tryDock = false
  // dockDistance = 1000
}
```

Rules:

1. Paths in the scenario are relative to `content/` unless absolute.  
2. Unknown keys: ignore with a single warning **or** hard-error — pick **hard-error on unknown keys** for sandbox defs (catch typos).  
3. Parser lives in `sim/` or `data/` (prefer small dedicated type, e.g. `SandboxScenario`).  
4. Document format in `content/sandbox/README.md`.

---

## Primary task B — three scenarios **[required]**

| id | Intent |
|---|---|
| `leo-coast` | Rails coast at 200 km; body 2; demo craft; ~20 steps. |
| `hohmann-raise` | From 200 km circular, `hohmannToAlt = 400000`; few post steps. |
| `dock-coplanar` | Primary + target same alt, phase 0; `tryDock = true`; loose dock distance. |

All synthetic; no install. Keep numbers consistent with existing demo body (R=600 km, etc.).

---

## Primary task C — Headless `--scenario` **[required]**

```text
dotnet run --project tools/Headless -- --scenario content/sandbox/leo-coast.scenario.cfg
dotnet run --project tools/Headless -- --scenario leo-coast
# second form: resolve under content/sandbox/<id>.scenario.cfg
```

Rules:

1. `--scenario` loads the file, applies fields to the session (bodies, craft, mode, steps, dt, burns, hohmann, target, dock, …).  
2. Explicit CLI flags **override** scenario values when both present (document precedence: CLI wins).  
3. stderr once at start: `scenario: id=… title=…`.  
4. Incompatible combos still error as today (e.g. physics + hohmann).  
5. Existing flag-only invocations (no `--scenario`) unchanged.

**Tests:**

1. Parse each of the three committed scenarios (no throw; id/title/body set).  
2. Unknown key in scenario text → error.  
3. Headless/session smoke: `leo-coast` advances ≥1 step; `hohmann-raise` ends with SMA near R+400 km; `dock-coplanar` can dock (or vessel count 1) with loose thresholds.  
4. CLI override: scenario steps=20 but `--steps 3` runs 3 (unit test on merge helper is enough).

---

## Primary task D — docs **[required]**

1. `SANDBOX.md` — mark S1 done when finished (status column).  
2. Root `README.md` — sandbox section with one `--scenario` example.  
3. `content/sandbox/README.md` — format + list of ids.

---

## Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --scenario leo-coast
dotnet run --project tools/Headless -- --scenario hohmann-raise
dotnet run --project tools/Headless -- --scenario dock-coplanar
```

---

## Out of scope

- Surface spawn (S2), time warp (S3), decouple-as-vessel (S4), moon SOI scenario (S5)  
- Stock content, Unity, joints, full flowMode  
- Career / contracts  

---

## When finished

Update **`STATUS.md`**. Update **`SANDBOX.md`** S1 row. Stop for a new `NEXT.md`.

---

## Human hand-off

```text
Working directory: Periapsis repo root
Instruction: Follow NEXT.md only. Sandbox roadmap is SANDBOX.md (read for context; implement S1 only).
git log -1 --oneline
```
