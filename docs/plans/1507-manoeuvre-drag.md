# Plan 1507: `-harness manoeuvre` "dragged Δv 512 vs 256"

**Branch:** `1507-manoeuvre-drag`. Task doc: `1507-manoeuvre-drag-task.md`.

## Problem

`-harness manoeuvre` failed on main with `dragged Δv 512 vs 256` (found by plan 1506). Question: does the game's handle drag depend on frame or tick length (a real bug after plans 1485/1494), or is the harness stale?

## Cause

The harness only. `ManoeuvreEditing.DragAdvance` integrates `rate * dt`, and `Hud` passes `Manoeuvre.Tick` the frame time it is given, so the game's Δv per drag is frame-rate independent. The check's expectation hard-coded a frame of 1/60 s; since plan 1485 a harness frame is `Harness.FixedStepSeconds` (1/30 s at the default high rate), so 50 frames of pull gave 50 * 307.2 / 30 = 512 m/s against an expected 256.

## Fix

The check expects `PullFrames * 307.2 * Harness.FixedStepSeconds`. A unit test (`A_held_drag_gives_the_same_dv_at_every_frame_rate`, 10/30/60/144 frames per second) pins the game's independence of the frame rate.

## Outcome

`-harness manoeuvre -site orbit` (`--max-fps 30`): 0 failures. `ManoeuvreEditing270Tests` 32 passed. 0 new warnings.
