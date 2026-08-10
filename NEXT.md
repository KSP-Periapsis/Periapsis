# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** undock CLI + SOI report — **accepted** (`STATUS.md`; 94 data + 228 sim green).

**Unity:** still deferred.

**Note:** Do not add stretch goals. Complete only the required tasks below.

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, `content/`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths. Do not write under a game install.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. Demo content stays **synthetic** (not stock).
7. Keep **all existing tests green**.
8. Prefer small commits. No Unity.

---

## Gaps this brief targets

| Gap | Deliverable |
|---|---|
| Patch gate is one-way (`needsMod` only) | `forbidsMod` skip when mod **present** |
| Thermal model unused on CLI | Headless `--thermal` on physics path |
| Overheat invisible | Print sticky fail once |

---

## Already done (reuse)

| Area | Location |
|---|---|
| `needsMod` parse + `presentMods` gate | `data/Patch` |
| `ThermalModel`, `ThermalState`, `ThermalProfile` | `sim/Thermal` |
| `PoweredPhysics` / `FlightSession` thermal hooks (if any) | check existing; wire if not |
| Headless `--physics`, `--atmosphere` | `tools/Headless` |
| needsMod fixtures | `content/fixtures/needsmod-*` |

---

## Primary task A — `forbidsMod` **[required]**

Mirror `needsMod` with the inverse gate (still **not** ModuleManager).

```text
@PATCH
{
  id = demo-forbid
  forbidsMod = StockLikePack
  EDIT { ... }
}
```

Requirements:

1. Parse `forbidsMod` like `needsMod` (repeated keys and/or comma-list — **same rules** as needsMod; document).  
2. Apply logic:
   - If any forbidden mod is in `presentMods` → **skip** whole patch; record skip reason.  
   - If patch has both `needsMod` and `forbidsMod`: all needs must be present **and** no forbid may be present; else skip.  
3. Empty / null `presentMods` ⇒ `forbidsMod` alone does **not** skip (nothing present to forbid); `needsMod` still skips as today.  
4. Unit tests: forbid present → skip; forbid absent → apply; both needs+forbids matrix (at least one combined case).  
5. Tiny fixture under `content/fixtures/` (or extend existing) + `data/README.md` note.

---

## Primary task B — Headless `--thermal` **[required]**

Expose the existing synthetic thermal model on the **physics** path.

```text
dotnet run --project tools/Headless -- --steps 30 --dt 1 --physics --no-handoff --atmosphere --alt 15000 --thermal --burn-seconds 0
```

| Flag | Meaning |
|---|---|
| `--thermal` | Enable thermal integration while in `--physics`. |

Rules:

1. Without `--thermal`, behaviour unchanged (no thermal state required).  
2. With `--thermal` but without `--physics` → **error** (thermal is physics-only this brief).  
3. Use a **documented synthetic** `ThermalProfile` (fixed constants in Headless/README — not stock).  
4. Drive heat with existing model inputs (atmosphere sample / dynamic pressure / solar term — whatever `ThermalModel` already supports). Prefer reusing the model API rather than inventing a second one.  
5. Track `ThermalState`; include `temp=` (K) on sample lines when enabled.  
6. On sticky overheat fail: stderr once `thermal: failed T=… max=…` (or equivalent). Do not crash.  
7. Pick profile max T high enough that normal LEO coast does not fail immediately, **or** provide `--thermal-max-t` — fixed high max + a unit test that forces fail via direct `ThermalModel` call is fine; CLI smoke only needs temp to move or stay finite.

**Tests:**

1. `--thermal` without `--physics` → error.  
2. Physics + thermal short run: temperature is finite; no throw.  
3. Unit test: overheat marks `IsFailed` sticky (may already exist — keep green; add only if missing).  
4. Default paths without `--thermal` unchanged.

---

## Primary task C — docs **[required]**

1. `data/README.md` — `forbidsMod` syntax + interaction with `needsMod`.  
2. Root / content README — `--thermal` one-liner and synthetic profile constants.  
3. No stretch section in STATUS; report only required work.

---

## Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 20 --dt 1 --physics --no-handoff --atmosphere --alt 15000 --thermal --burn-seconds 0
dotnet run --project tools/Headless -- --steps 10 --dt 1 --physics --burn-seconds 5
```

---

## Out of scope

- Stock ablators / convection curves  
- ModuleManager parity beyond needs/forbids  
- Unity  
- Rails-mode thermal  
- Stock body µ / residual `.mu` / joints  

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
