# Plan 699: the Whiplash's afterburner flame at its nacelle exit; an untracked rock's title

**Fixes:** the known-bugs entry "Plume fit: the Whiplash's afterburner starts inside its nacelle" (its Whiplash part; the four harness limits stay, retitled).

## Problem

1. `turboFanEngine` anchors its flame on `smokePoint`. `ExhaustRules.TryMeasureBellExit` ignores vertices further from the axis than `max(0.6, 2 x thrust radius)`; the nacelle is 0.625 m from its axis, so its end ring (1.0 m below `smokePoint`) was dropped and the flame started on a ring 0.25 m below it, 0.75 m inside the nacelle (fit `widths 0.01/0.01/0.01/0.87`).
2. In the tracking station an untracked rock's title ("Unknown Object") was cut off by the Rename button (plan 688).

## Change

- `TryMeasureBellExit` takes `minReachMetres` (default 0.6, unchanged); `PlumeNodes.Capture` passes 0.8 for an afterburner flame.
- The info panel offers Rename (button and click on the name) only when the object is not an untracked rock (`TrackText != "Track"`); the original renames a rock once it is tracked. `-harness tracking` checks both states.

## Outcome

- `PERIAPSIS_PLUME_FIT=1 -harness plumes` (full, 114 nozzles): `turboFanEngine` flame 0.500 against rim 0.625, `startOffset 0.000`, widths `0.91/1.05/1.00/1.00` (before `0.01/0.01/0.01/0.87`, startOffset -0.750). Every other row has the same flame, rim and startOffset as before (only picture noise of 0.01 m in widths).
- `-harness tracking` at 1600x900: passed, title fits.
