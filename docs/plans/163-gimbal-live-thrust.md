# 163-gimbal-live-thrust.md — gimbal torque comes from live engines only

**Status:** DONE (2026-10-10).
**Branch:** `163-gimbal-live-thrust`

## Why

Found after plan 162: `ThrustForceNewtons` includes dry thruster groups (burned-out solid motors still attached), and
the gimbal mounts' total thrust used it, with every activated engine getting a gimbal share. Dry engines therefore kept
adding gimbal torque to the live engine.

## Change

`StepPowered` takes the total from `ActiveEngines.LiveGroups` and passes the live engine part ids to
`BuildGimbalMountsForVessel`, which uses them instead of `ActivatedPartIds` when present.

## Tests

`GimbalLiveThrust163Tests.A_dry_gimbaled_engine_adds_no_control_torque`: a gimbaled liquid engine plus a gimbaled
solid motor with 0 fuel; the pitch deflection after a pitch command matches the liquid engine alone (within 5%).
Fail-before evidence: see Outcome.

## Outcome

- New `GimbalLiveThrust163Tests` (1). Fail-before: with the sim change stashed, deflection with a dry gimbaled motor
  is 4.87e-3 rad against 9.74e-3 for the live engine alone (the dry motor doubled capacity); with the change they match.
- Existing `GimbalEndToEndTests` fixture tank held about 2 kg of propellant and ran dry after one step, which the old
  nameplate total hid; the fixture's engine fuel is now 4000 units so the engine is genuinely live.
- Data 736, Sim 2082.
