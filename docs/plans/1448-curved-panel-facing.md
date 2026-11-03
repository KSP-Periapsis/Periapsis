# 1448: curved-panel module test fails after the fixed-panel facing change

**Fixes:** the failure of `ModuleBehaviourFlightTests.A_curved_panel_in_full_sun_gives_its_config_rate_when_extended_and_nothing_when_retracted` introduced by plan 1438 (commit 929816c8).

## Cause

Plan 1438 made a fixed panel's facing go through `CraftAssembly.PartAxisToBody` (model +Z of an unturned part is body -Y, as drawn). The test put the sun on body +Z, the old X-mirror facing, so
the panel (no fan in this fixture, so a fixed panel) saw the sun edge-on and made 0 EC/s. The code is right (it agrees with the drawing and `FixedPanelFacingTests`); the fixture's sun direction was stale.

## Change

The test takes the sun along `PartAxisToBody(Identity, DefaultPanelFacingLocal)`. No production change.
