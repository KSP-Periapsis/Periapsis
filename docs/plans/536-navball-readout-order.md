# 536 - Navball readout click order

**Branch:** `536-navball-readout-order`

## Problem

Owner, 2026-10-23: the clickable box above the navball cycled sea level ("water" icon), then degrees (heading), then back to radar altitude ("surface"). The owner wants the surface height to come after the water, not the degrees.

## Change

`HudText.NextHeadingBoxMode` only. The stored mode numbers (0 radar, 1 sea level, 2 heading) and their labels and values are unchanged, so a saved choice stays valid and the default stays the radar altitude.

- Old click order: radar altitude, sea level, heading, radar altitude.
- New click order: sea level, radar altitude, heading, sea level. From the default (radar altitude) the clicks go heading, sea level, radar altitude.

Tests: `LandingAids386Tests` (order) and the `LandingCheck` harness (click sequence) follow the new order.

## Outcome

See the merge commit; sim tests for the box pass.
