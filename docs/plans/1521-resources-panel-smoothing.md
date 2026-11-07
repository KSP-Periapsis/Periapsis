# 1521: the resources panel shows a one-second average rate

**Owner report (2026-11-07):** with engines burning, the flight resources overview flickers.

## Problem and root cause

`ResourcesPanel.Refresh` runs every rendered frame and `ResourceRows.RateTracker` took the rate as the change of the shown amount since
the previous refresh divided by the universal time between the two. Since plans 1485/1494 a flight is simulated in fixed ticks (30 Hz
high, 10 Hz low), so the amount only changes on a frame that follows a tick. Worked numbers for a 3 units/s drain, 30 Hz ticks, 60 Hz
frames: frames alternate between a change of 0.1 unit (6.0/s shown) and no change (0/s, which `RateText` shows as nothing). At 10 Hz
ticks and 60 Hz frames five of six frames read 0 and the sixth 6x the real value. Before the fixed ticks every frame was a step, so the
per-frame difference was steady. Confirmed by the hand-value test `A_per_frame_difference_would_have_flickered_at_these_rates` and by
reading the code path (the panel is refreshed once per frame from `Hud`); the amounts themselves are right.

## Change

- `ResourceRows.RateTracker` keeps samples of (universal time, amount) over `RateWindowSeconds` (1.0 s of sim time, not frames) and
  returns (oldest in window - now) / span. One sample added per frame, old ones skipped by a head index (no per-part work, no allocation
  after the list has grown). Under time warp the window is in sim seconds, so a big step leaves the last two samples and the rate stays right.
- No rate until the samples span `MinRateSpanSeconds` (0.25 s), so a single tick never reads as the rate.
- The window restarts when the scope toggle, the stage index (`ResourceSummary.ThisStage`) or the row's capacity changes (a staging drops
  tanks), and when universal time goes backwards, so a stage change shows its own rate within 0.25 s instead of a blend. A paused game
  (same time) keeps the last average.
- EC on the whole vessel still comes from the sim's net rate (exact, not tick-dependent), unchanged.
- The panel has no "time left" readout; `ResourceSummary.EcTimeToEmpty`/`EcTimeToFull` come from the sim's net rate and have no reader in
  the Godot head, so nothing else derived from a per-frame rate needed changing.

## Tests

`tests/Periapsis.Sim.Tests/ResourceRateTrackerTests.cs`: uneven tick deltas (30 and 10 Hz ticks against 25 to 144 Hz frames) give a rate
within one tick of the true value on every frame after warm-up and never null; staging, a stage index change, time going backwards each
restart the window; pause keeps the average. `StageUiRulesTests` and `ResourceSummaryTests` still pass.

## Outcome

Quick-tier tests and the build of `sim/` and `godot/` run on the branch; no harness scenario or screenshot (owner asked for none; the
logic is pure and covered by the tests above).
