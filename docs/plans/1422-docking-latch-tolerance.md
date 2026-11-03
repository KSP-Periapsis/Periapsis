# 1422: Docking latches only when nearly straight and slow

**Status:** done. **Branch:** `1422-docking-latch-tolerance`.

## Problem

Owner (2026-11-02): docking is far too forgiving, a pair docked at about 30 degrees.

## Diagnosis

`DockingMagnet` hardcoded one facing test (`MinForwardDot = 0.5`, 60 degrees, each port's axis against the line between them) and used the 1 m capture range for the latch, with no check of how aligned the two faces were or how fast they closed.

## Fix

- `DockingMagnet.LatchSpec` (capture range, minimum facing dot, maximum relative speed) is read from each port's `ModuleDockingNode` keys `captureRange`, `captureMinFwdDot`, `captureMaxRvel` (the pattern of `GrappleCapture`). The stock port files carry none of them and no public source available to the build gives a default, so absent keys take `LatchSpec.Default`: 5 degrees (`cos = 0.9962`) and 1 m/s, capture range 1 m. **The 5 degrees is the owner's design choice, 2026-11-02 ("it is a game after all").**
- `CanLatch`: within range, the two port axes opposed within the limit, relative speed under the limit. The pair's stricter limits apply.
- `ApplyDockingMagnet` raises the auto capture only when `CanLatch` holds. Outside it the magnet still pulls (acquire range and force unchanged), nothing latches.
- Not done: roll alignment (no key in the stock files); the manual Dock button keeps its distance and speed gate (`DockingProximity`).

## Tests

`DockingMagnetTests.Latch_needs_faces_nearly_straight_and_slow_closing` (30 degrees refused, 4 degrees and straight slow latch, fast and far refused); harness `docking` (straight slow approach still latches).
