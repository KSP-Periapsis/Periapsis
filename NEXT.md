# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** multi-vessel world + dock capture — **accepted** (`STATUS.md`; 65 data + 153 sim green).

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. Keep **all existing tests green**.
7. Prefer small commits.
8. Save write-back is **partial** (vessels + ORBIT), not full career `GAME`.

---

## Already done

| Area | Notes |
|---|---|
| `World` advance, FromFlightSave, TryDock, FindDockablePairs | `sim/World/World.cs` |
| Flight vessel extract, docking proximity | `sim/Save/`, `DockingProximity` |
| OrbitConfigMap write | `OrbitConfigMap` |

---

## Primary task — save write-back + undock

### Read

1. `docs/01` §12.4–§12.5 (VESSEL / ORBIT shape)  
2. Existing `World`, `FlightVesselSnapshot`, `OrbitConfigMap`, `ConfigWriter`

### 1) Export vessels to config text **[required]**

```text
World.ToFlightStateTree() → Config tree
// or ToFlightSaveText() → string
```

Minimum content:

```text
FLIGHTSTATE
{
	// optional: UT or similar if you store it as a pair
	VESSEL
	{
		name = ...
		sit = ...   // optional; raw string if present on snapshot, else omit or Bound/Escape mapping — document
		ORBIT { SMA... REF }   // via OrbitConfigMap, §12.5 field order
		PART
		{
			name = ...
		}
		// one PART per known part name, or a single placeholder PART if none
	}
}
```

Round-trip test:

1. Parse fixture with two vessels → World  
2. Export → parse again with `FlightSave.FindVessels`  
3. Same vessel count; SMA/ECC/REF match within tolerance; part name lists match  

Optional wrap with outer `GAME { }` — if you do, document; `FindVessels` should still find nested VESSELs.

### 2) Undock **[required]**

```text
World.Undock(vesselIndex, fractionMass = 0.5, separationDistance)
  → UndockResult
```

Synthetic policy (document):

1. Vessel must have inventory mass or at least be splittable; if only one “logical” docked blob, allow undock anyway by cloning orbit.  
2. Create vessel B:  
   - Mass/inventory split: dry mass × fraction to B (keep A dry > 0); tanks split by amount × fraction or give B empty tanks — **prefer** proportional amount split on each tank.  
3. Place B’s state: same elements initially, then offset position along a separation direction (e.g. orbit normal or radial) by `separationDistance`, re-elementise B (and optionally A if you adjust mass only).  
4. Both remain in World; count +1.

If inventory missing, still spawn B with same orbit + positional offset and re-elementise.

**Tests:**

1. After successful dock (count 1), undock → count 2.  
2. Both vessels have finite elements; relative distance ≥ separation × 0.5 (or ≥ separation if you only move B).  
3. Mass conservation: m_A + m_B ≈ m_combined (if inventories used).  
4. Export after undock still round-trips vessel count.

### 3) Docs

Update `sim/README.md`: write-back coverage, undock policy.

### Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install.

---

## Stretch (at most one)

**A.** CLI `--mode sfs-vessels --root`  
**B.** Momentum-weighted dock (revisit)  
**C.** `sit` string from `OrbitSituation` when exporting

---

## Out of scope

- Full career fields (contracts, funding, …)  
- Soft-dock ports / orientation  
- Jointed vessels  
- Unity  
- Stock body catalogue  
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
