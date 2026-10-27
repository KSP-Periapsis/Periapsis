# 689: the map's overlays move into the rail's Overlays tool

**Fixes:** owner feedback on plan 685 (2026-10-27): a new button beside the network's one; "when creating new buttons, please use the right menu".

## Done

- The rail (`ToolRail`) has an Overlays tool; its panel (`OverlaysPanel`) lists the entries of an `OverlayRegistry` (`MapView.Overlays`) under group headings, each a row that switches the overlay, with a detail line.
- Registered: Resources / "Ore abundance" (listed once a body is surveyed) and Network / "Communication links" (listed while the game's network is on; a press cycles this vessel, all, off). The two standalone map buttons are gone. A new overlay is one `Register` call.
- The abundance scale is a legend pill at the top centre while the overlay is on (the network's signal pill sits under it).
- The overlay sphere uses a shader: diagonal screen-space stripes with gaps, the bands partly see-through (`AbundanceStripePeriod`, `AbundanceStripeDuty`, `AbundanceBandOpacity`; owner observation, numbers `[H]`, docs/25 §11.9).
- AGENTS.md: new map/flight toggles go into the right-hand menu.
- Harness: `-harness map -site orbit` with `PERIAPSIS_MAP_PHASE=survey` opens the tool, presses the row, reads the legend; `survey-overlay.png` is the shot.

## Not covered

The tracking station reuses `MapView` but has no rail, so there the overlay stays on and its legend shows; a switch for it there is not built (plan 692 adds it).
