# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** craft assembly poses + CoM — **accepted** (`STATUS.md`; 65 data + 137 sim green).

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths (fixtures only for primary).
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. Keep **all existing tests green**.
7. Prefer small commits.
8. Save support is **partial extract**, not full career `GAME` load.

---

## Already done

Craft/PART catalogue, assembly CoM, spawn, full sim stack.  
This brief: **flight save vessel slice** + **docking proximity** (synthetic thresholds).

---

## Primary task — VESSEL snapshot from save text + dock check

### Read

1. `docs/01` §12.4 (`GAME` / `FLIGHTSTATE` / `VESSEL` outline), §12.5 (`ORBIT`)  
2. `docs/09` §1.3 (`ORBIT` fields, `sit` tokens as optional data)  
3. Existing `OrbitConfigMap`, `ConfigParser`

### 1) Minimal flight vessel extract **[required]**

From a config tree or text that contains one or more `VESSEL` nodes (may be embedded under `FLIGHTSTATE` / `GAME`):

```text
FlightVesselSnapshot
  Name?          // pair name if present
  Sit?           // raw sit string if present
  Orbit          // required: map ORBIT child via OrbitConfigMap
  PartNames[]    // from each PART child's name= or part= pair (document which keys you accept)
```

```text
FlightSave.FindVessels(tree or text) → IReadOnlyList<FlightVesselSnapshot>
```

**Tests (string fixtures):**

1. Single VESSEL + ORBIT + one PART name → parse.  
2. Two VESSELs under FLIGHTSTATE → count 2.  
3. Missing ORBIT → skip vessel or fail that vessel with reason (document).  
4. Round-trip: snapshot.Orbit → write ORBIT node → re-parse angles/SMA (reuse existing map tests style).

Do **not** require full `GAME` header or all career nodes.

### 2) Snapshot → RailsVessel **[required]**

```text
FlightVesselSnapshot.ToRailsVessel(bodyCatalogue or single BodyRecord matching REF) → RailsVessel
```

- `REF` must resolve to a body with μ (synthetic catalogue in tests).  
- UT from `EPH` or 0 — document.  
- Inventory optional empty.

**Test:** fixture ORBIT about body id 1 → circular/elliptical rails vessel propagates one step without throw.

### 3) Docking proximity **[required]**

Pure helper (synthetic thresholds, **not** stock-claimed):

```text
DockingProximity.Evaluate(r1, v1, r2, v2, maxDistance, maxRelSpeed)
  → { Distance, RelSpeed, WithinDistance, WithinSpeed, CanDock }
```

`CanDock = WithinDistance && WithinSpeed`.

**Tests:**

1. Far apart → cannot dock.  
2. Close, low rel speed → can dock.  
3. Close, high rel speed → cannot.  
4. Threshold edges documented (≤ vs <).

Optional: evaluate two `RailsVessel`s about same body using their states.

### Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install for primary. Update `data/README.md` and/or `sim/README.md`.

**Layering:** save extract can live in `data/Save/` or `sim/Config/`; docking in `sim/`. Avoid circular refs.

---

## Stretch (at most one)

**A.** CLI `--root --mode sfs-vessels`: count VESSELs across `saves/**/*.sfs` (best-effort; warn on failures).  
**B.** Capture: if CanDock, merge inventories bookkeeping-only (sum masses) — no orbital merge physics.  
**C.** After CoM craft spawn, docking check vs a second vessel on same orbit different anomaly.

---

## Out of scope

- Full persistent.sfs / career  
- Soft dock / port orientation alignment (unless trivial)  
- Multi-body joined vessel after dock  
- Unity  
- Residual `.mu`  
- Stock body μ  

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
