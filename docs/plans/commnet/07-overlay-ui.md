# CommNet 07: map view connection overlay and signal UI

**Status:** DONE (2026-10-20), plan 429 (with steps 05, 06 and 08), except the tracking station's per-vessel pill and the antenna window's combined power. The signal indicator sits under the status readout (the top right is too narrow at 1280 x 720), the map button and the vessel's signal pill at the top centre; the mode is a setting of the player. The record is `docs/38` section 8, item 17.

**Size:** L. **Depends on:** 03, 04. **Ships:** link lines in the map and tracking station, per-vessel signal indicators and a network panel.

## Goal

The player sees the network: lines between connected nodes coloured by signal strength, ground stations drawn on the home body, the controlled vessel's path highlighted, and the signal strength in the flight and map UI. Blocked and out-of-range links can be shown dim for diagnosing.

## What exists to build on

The Godot map view (plans 269, 270, 331, 342), orbit lines and markers (`OrbitLines`, `MapCameraRules`), the tracking station (334, 344), the flight tool rail (277, 340), vessel list entries, step 03's `Connection` output.

## Data to decode

None. Colours: the original uses a strength ramp (red low to green high, with a thinner or dashed line for a weak link) **[VERIFY by screenshot]**; ground station icons from the UI atlas if present, else drawn markers.

## New shared sim rules

`NetworkOverlayModel` in `sim/Presentation`: from the solve, the list of drawable links (endpoints, strength band, on the controlled path or not) and the station markers; the controlled vessel's connection summary text. Decimation: only draw links of vessels in the current map view focus or the controlled vessel's path (setting to show all).

## UI

- Map: a toolbar toggle "show network" (also in the settings), lines for links, a thicker line for the controlled path, station markers, an info line for the controlled vessel ("signal 62 %, path via Relay 3").
- Flight: a signal bars icon beside the staging stack; a hover tooltip lists the path.
- Tracking station: a column or pill for connected or not; the vessel info shows signal.
- Part window of an antenna: its contribution (power, combined).
- Both window sizes; no clipping; lines stay thin and do not cover the orbit lines.

## Save format

The toggle's state is a setting (not per game).

## Verification

Unit: the model for a hand-built network gives the expected links, bands and path flags. Harness: map scenario with a relay and a probe; screenshot the line states (strong, weak, blocked); toggle off and assert nothing draws; check performance (draw call and node count for 20 vessels).

## Risks

Line clutter on large fleets: default to the controlled vessel path plus its direct links. The map's line renderer must handle two points a very large distance apart (precision, `docs/19` camera origin contracts): reuse the orbit line technique.

## Owner observations needed

Optional: screenshots of the original overlay for colours and which links it draws.
