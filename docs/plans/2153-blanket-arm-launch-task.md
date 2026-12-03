# Task 2153: the blanket arm at launch

Read `docs/plans/2153-blanket-arm-launch.md`.

## Source files to read

- `sim/Physics/SupportPointCache.cs`, `data/Parts/PartHullPoints.cs`: the hull is the mesh points.
- `sim/Presentation/DemoFreePlaySession.cs`: `ResolveImpactCascade` (plan 1721).
- `sim/Presentation/DemoFreePlaySession.FacilityCollision.cs`: `AttachFacilityCollision`.
- `godot/Scripts/Boot.cs`: `BuildSiteFrame`, the attach.

## Implementation blocks

1. Re-measure: sweep with the arm alone, the 13-part sweep, a powered launch with the arm.
2. `DeployableArmPadFlightTests` and the `BuildRealWorld` parameters.
3. The arm back in `PartSweepDefaults`.
4. `known-bugs.md`, `ModCompatibilityNotes.cs`, `docs/43-mod-compatibility.md`.

## Acceptance criteria

- [x] Re-measured: no loss at launch on main in the sweep (arm alone and 13 parts) or in a powered launch.
- [x] A test that guards it (fails with no collision world, passes with it).
- [x] The arm is in the sweep's defaults.
- [x] The stale known-bugs entry deleted; the compat row and generated doc updated.
- [x] Quick tier: Data 1395 passed, Sim 6353 passed (1 skipped), ModHost 663 passed; targeted install-backed 23 passed; Godot build 0 warnings.
- [x] Sweep with the new defaults (13 parts incl. the arm): passed, 15 launched, 13 swept.
