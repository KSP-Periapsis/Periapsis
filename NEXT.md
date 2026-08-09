# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** flight-save VESSEL extract + docking proximity — **accepted** (`STATUS.md`; 65 data + 147 sim green).

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. Keep **all existing tests green**.
7. Prefer small commits.
8. Dock “capture” is **bookkeeping + optional orbit freeze**, not soft-body ports or joint physics.

---

## Already done

| Area | Notes |
|---|---|
| `FlightSave` / `FlightVesselSnapshot` → rails | `sim/Save/` |
| `DockingProximity` | distance + rel speed |
| Craft, assembly, full orbital/physics stack | `data/`, `sim/` |

---

## Primary task — multi-vessel world + dock capture

### Read

1. Existing `FlightSave`, `DockingProximity`, `RailsPropagator`, `FlightSession`  
2. `docs/09` §2.8 (graph merge on dock — **inventories / point-mass only**)

### 1) World / scene container **[required]**

```text
World
  Bodies: catalogue + optional fixed positions map
  Vessels: list of RailsVessel (or dual-mode sessions — rails-only is enough)
  UT: shared mission time
```

```text
World.AdvanceRails(Δt, maxStep)  // advance every vessel to UT+Δt (or each has own UT — prefer sync all to max UT / shared clock)
```

**Policy (document one):**

- Shared `World.UT`; each vessel’s UT is set equal after advance.  
- Body positions fixed map for the interval (as in prior tests).

**Tests:** two vessels on different circular orbits; after advance, both UTs match; anomalies progressed.

### 2) Load world from save text **[required]**

```text
World.FromFlightSave(text, bodyCatalogue) → World
```

- Uses `FlightSave.FindVessels`.  
- Skips vessels whose REF is unknown (list them).  
- World.UT = max EPH among loaded vessels or 0.

**Test:** fixture with two VESSELs → world vessel count 2.

### 3) Dock capture (bookkeeping) **[required]**

```text
World.TryDock(vesselIndexA, vesselIndexB, maxDistance, maxRelSpeed)
  → DockResult { Success, Reason }
```

On success (CanDock):

1. Merge **inventories** if both have them (sum dry mass; concatenate tanks — document). If no inventory, skip mass merge.  
2. Remove vessel B from the world (A survives as the combined point mass).  
3. Orbital state: keep **A’s** elements/state (simple). Do not attempt momentum-weighted orbit unless easy — if you do, document and test.  
4. Optional: set a flag/name suffix on A like ` (docked)` — not required.

**Tests:**

1. Two vessels close + slow → Success; count becomes 1.  
2. Far → fail; count unchanged.  
3. Fast relative → fail.  
4. If inventories present, combined mass ≈ sum (fixture).

### 4) Convenience **[required]**

```text
World.FindDockablePairs(maxDist, maxRelSpeed) → list of (i,j)
```

**Test:** three vessels, only one pair within limits.

### Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install. Update `sim/README.md`.

---

## Stretch (at most one)

**A.** CLI `--mode sfs-vessels --root` count vessels in saves.  
**B.** Momentum-weighted state on dock (mass-weighted r,v then re-elementise).  
**C.** Undock: split mass 50/50 and offset positions slightly (synthetic).

---

## Out of scope

- Port orientation / roll alignment  
- Jointed multi-part physics after dock  
- Full GAME write-back  
- Unity  
- Stock body μ  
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
