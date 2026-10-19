# 392 - Staging order audit (no bug found)

**Status:** DONE (2026-10-19). Tests and docs only. **Branch:** `392-staging-order`

## Owner report
A loaded craft seemed to stage in reverse. The owner has since confirmed the staging was right (a 14-stage craft was misread).

## Method
`StagingOrder392Tests` walks every stock craft in `Ships/VAB` and `Ships/SPH` (denominator 57 files): the editor draft must list the highest `istg` as the top row with the same parts, flight must start at the file's maximum `istg`, and the first Space must fire it and count down.

## Findings
- 41 crafts load into the editor and fly; 16 old-format crafts (M2X/M3X) do not load a draft and were skipped by owner scope (not chased).
- Editor top row equals `istg` max in 41 of 41; flight starts at that stage in 41 of 41 and drops by one per Space.
- The first Space lights a new engine in 39 of 41 (the other two have no engine at the top stage). Clamps at the top stage are released in every case; 9 crafts carry clamps and 6 release at the first Space, the other 3 stage them one lower, as docs/01 12.6.2.5 allows.
- Reading, writing, display and firing agree with docs/01: higher `istg` fires first, stage 0 last. Nothing was changed.

## Tests
`StagingOrder392Tests.Stock_craft_first_Space_fires_the_top_stage_in_flight_and_editor_lists_it_first` (install-backed, about 2 minutes).
