# 126-harness-plane-placement.md — The harness places planes level along their nose

**Status:** DONE (2026-10-10). Harness only, plus a known-bugs data point.
**Branch:** `126-harness-plane-placement`

## Goal

`PeriapsisHarness.PlaceOnReentry(..., "prograde"/"retrograde")` puts any craft flying straight and level along its
cockpit's nose, so plane cases can be measured in flight.

## Problem

Plan 125's live check placed the stock `Mallard` "prograde" at 3 km and 150 m/s, and it tumbled at once (pitch 76°,
roll 90°). The harness pointed body +Z along the velocity. Body +Z is a rocket's thrust axis, but a plane's control
frame is turned 90° from it (plan 089's `ControlFrame`), and nothing set the roll.

## Solution

The harness builds the wanted control attitude (control +Z along the nose direction, control +Y toward local up, so
the wings are level) and converts it to the body attitude with `ControlFrame.Inverse`. For a rocket (identity control
frame) only the roll about the nose changes.

## Outcome

- **Mallard placed prograde at 3 km, 150 m/s, no input:** max tilt 0.61–0.91° over 4–10 s (before: tumbling).
- **Airbrakes (plan 125), level coast for 10 s:** brakes off 150 → 94.46 m/s; brakes on 150 → 93.30 m/s, with both
  airbrakes at 70° and cube blend +1.00. The airbrakes are small against this plane's very high baseline drag.
- **Baseline drag, assist off, surfaces neutral:** 136 kN at 118 m/s, lift 50 kN. Not plan 125's doing; recorded in
  known-bugs (plane entry).
