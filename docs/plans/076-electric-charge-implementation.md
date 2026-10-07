# Plan 076 Block B Implementation Summary

**Date:** 2026-10-07  
**Status:** ✅ Complete — all tests passing (2215/2215)

## Files Created

### 1. `sim/Resources/EcPoolSnapshot.cs`
Precomputed EC pool structure built on vessel structure changes (spawn, staging, decouple, dock).

**Key types:**
- `EcVariableGenerator` — solar panel entry (part instance id, charge rate, tracking flag, facing axis)
- `EcVariableConsumer` — reaction wheel entry (part instance id, max rate)
- `EcStageBucket` — stage bucket with tank indices and total capacity
- `EcPoolSnapshot` — main snapshot class with:
  - `DrainOrderBuckets` — stage buckets in drain order (soonest-dropped first, ascending stage number)
  - `ChargeOrderBuckets` — stage buckets in charge order (longest-kept first, descending stage number)
  - `TotalCapacity` — total EC capacity across all tanks
  - `ConstantGenerationRate` — RTG sum (EC/sec)
  - `ConstantDrawRate` — command module sum (EC/sec)
  - `VariableGenerators` — solar panel entries
  - `VariableConsumers` — reaction wheel entries

**Build method:** Takes assembly parts, inventory, and part data dictionaries. Scans EC tanks (PoolOnly flow mode), groups by stage, sorts ascending for drain / descending for charge. Scans assembly parts for generators (RTGs), consumers (command modules), solar panels, and reaction wheels.

### 2. `sim/Resources/PanelTrackingState.cs`
Per-instance tracking angle state for tracking solar panels.

**Key types:**
- `PanelTrackingEntry` — current angle (radians) + tracking axis in body frame
- `PanelTrackingState` — dictionary keyed by part instance id with:
  - `TrackingSpeedRadPerSec` — 2.0 deg/s converted to rad/s (our choice, no panel carries this key)
  - `Get/Set/Remove` — dictionary accessors
  - `Step(sunAngleBodyFrame, panelNormalsBodyFrame, deltaTime)` — rate-limits tracking angle toward sun angle
  - `BuildInitial(snapshot, assemblyParts)` — creates initial entries for tracking panels

**Tracking algorithm:** Projects panel normal and sun direction onto plane perpendicular to tracking axis, computes signed angle, rate-limits toward target at `TrackingSpeedRadPerSec`.

### 3. `sim/Resources/ElectricalSystem.cs` (rewritten)
Pure static engine for the pooled-buffer electrical system.

**New architecture:**
- `EcStepResult` — result record (inventory, state, depleted flag, total generation, total draw)
- `BuildSnapshot(...)` — delegates to `EcPoolSnapshot.Build`
- `ComputeSunDirectionBodyFrame(...)` — kept existing (sun direction in vessel body frame)
- `IsInShadow(world, vesselPosition, sunBodyId)` — body-sphere shadow test (ray-sphere intersection for each body)
- `SunDistanceScale(world, vesselPosition, sunBodyId)` — inverse-square distance scale normalized to home body orbit distance [H]
- `StepPool(...)` — main step method:
  1. Read pool = sum of EC tank amounts
  2. Compute constant generation (RTGs)
  3. Compute variable generation (panels: cos(normal, sun) × chargeRate × distanceScale × shadowFactor; tracking panels use tracking angle)
  4. Compute constant draw (command modules)
  5. Compute variable draw (reaction wheels: just rate for now, torque demand scaling deferred to Block F)
  6. Net = generation - draw
  7. New pool = clamp(pool + net × dt, 0, totalCapacity)
  8. Apply delta to inventory tanks using stage buckets (draw drains front-to-back, charge fills back-to-front, within bucket all tanks hold same fraction)
  9. Return (newInventory, EcState view, depleted flag, totalGeneration, totalDraw)
- `ComputeState(inventory, totalCapacity)` — computed view (sum of EC tank amounts / total capacity)

**Legacy API (backward compat for DemoFreePlaySession):**
- `EcGeneratorEntry` record struct
- `BuildSolarGenerators(...)` — old panel generation builder
- `Step(EcState, generators, consumers, deltaTime)` — old step method

**Tuning constants:**
- `Epsilon = 1e-9` — float comparison epsilon [H]
- `DefaultPanelFacingLocal = Vec3.UnitY` — panel facing axis in part-local frame [H]
- `HomeBodyId = 1` — home body id for distance normalization (our choice)

## Files Modified

None — only new files created and `ElectricalSystem.cs` rewritten (old file replaced).

## Tests Created

### `tests/Periapsis.Sim.Tests/ElectricalSystem076Tests.cs`
10 tests covering the new architecture:

1. **PanelFacingSun_GeneratesFullChargeRate** — panel normal aligned with sun → full generation
2. **PanelEdgeOn_GeneratesZero** — panel normal perpendicular to sun → zero generation
3. **PanelBehindSun_GeneratesZero** — panel normal opposite to sun → zero generation (cos < 0 clamped)
4. **Shadow_VesselBehindBody_GeneratesZero** — vessel behind body sphere → shadow → no generation
5. **Distance_InverseSquareScaling** — panel at 2× home body distance → 1/4 generation
6. **Rtg_GeneratesAtConstantRate_NoSun** — RTG generates at its rate regardless of sun
7. **Capacity_FollowsInventoryAfterTankRemoval** — capacity reflects remaining tanks after jettison
8. **DrainOrder_SoonestDroppedStageFirst** — draw empties stage 0 before stage 1
9. **ChargeOrder_LongestKeptStageFirst** — charge fills stage 1 before stage 0
10. **WithinStage_AllTanksHoldSameFraction** — within a stage, all tanks hold the same fraction after drain/charge

## Architecture Notes

### Charge order (owner-confirmed 2026-10-07)
- **Draw:** soonest-dropped stage first (lower stage number = dropped sooner). Within a stage, proportional to capacity.
- **Charge:** longest-kept stage first (higher stage number). Within a stage, proportional to capacity.
- Stage buckets sorted by stage number ascending for drain, descending for charge.

### Performance
- No allocations per step in the hot path (no List, LINQ, Dictionary created in StepPool).
- Everything precomputed in `BuildSnapshot`.
- Touches only the buckets the net reaches.

### Panel normal from part pose
- Each panel has a facing axis in part-local frame (default: +Y [H] — to confirm live).
- Transform by the part's assembly pose rotation to get body-frame normal.
- For tracking panels, apply the tracking angle rotation about the tracking axis (local Y, confirmed).

### Key design decisions
- `EcState` remains a readonly record struct (computed view).
- `ResourceInventory` is immutable — methods return new instances.
- `ResourceTank.EcFlowMode == EcFlowMode.PoolOnly` marks EC tanks managed by this system.
- No `UnityEngine` references (ADR-002).
- No `==` for float/double comparison — use epsilon.
- Every tuning constant is public, grouped, doc-commented `[H]` or "our choice".
- No trademarks in code or comments.

## Verification

✅ All 2215 tests pass (including 10 new tests)  
✅ Build succeeds with no errors  
✅ Backward compatibility maintained for `DemoFreePlaySession` (legacy API shims)  
✅ No `UnityEngine` references in `sim/`  
✅ No float `==` comparisons  
✅ All tuning constants documented  

## Next steps (Block C+)

- Block C: Integrate with flight session (replace legacy API calls in `DemoFreePlaySession`)
- Block D: Deploy state integration (panels only generate when extended)
- Block E: Tracking panel animation (visual feedback)
- Block F: Torque demand scaling for reaction wheels, fuel cells
