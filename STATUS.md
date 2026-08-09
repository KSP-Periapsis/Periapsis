# STATUS — implementer report

**Brief:** `NEXT.md` (flight-save VESSEL extract + docking proximity)  
**Date:** 2026-08-09  
**Prior:** craft assembly poses + CoM accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 65 data + 147 sim green; next brief is multi-vessel world + dock capture.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `sim/Save/FlightVesselSnapshot.cs` | name, sit, orbit, part names; ToRailsVessel |
| `sim/Save/FlightSave.cs` | FindVessels (skip missing ORBIT) |
| `sim/Vessel/DockingProximity.cs` | synthetic distance/speed gate |
| `tests/.../FlightSaveTests.cs` | parse, skip, round-trip, rails step |
| `tests/.../DockingProximityTests.cs` | far/close/speed/edges |

### Changed

| Path | Change |
|---|---|
| `sim/README.md` | flight save + docking notes |
| `data/README.md` | points to sim for VESSEL extract |
| `README.md` | status row |

### Policies

- Missing ORBIT on a VESSEL → **skip** (not throw).
- PART names: prefer `name`, else craft `part` + id strip.
- Rails UT = ORBIT `EPH`.
- Dock: inclusive ≤ on distance and relative speed; not stock-claimed.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install.

**Counts:** data 65 + sim 147 = **212** (prior 137 sim + ~10 new).

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Full career GAME schema | docs/01 §12.4 | Partial extract only. |
| Soft dock / port alignment | — | Out of scope. |

## 4. Skipped

- Stretch A (CLI sfs-vessels)  
- Stretch B (inventory merge on dock)  
- Stretch C (dock check after craft spawn)  

Primary acceptance only.
