# Threaded fuel drain inside a tick (idea)

**Status:** idea for later (owner, 2026-11-10: note it, not for implementation now).

## Goal

Spread the per-tick fuel drain (engines drawing from their tanks) over several cores, the way the aero sampler
already does with `Parallel.For` (`sim/Aero/VesselAeroSampler.cs`), and join before the tick's mass and thrust
are computed. It must stay inside the tick: the drained amounts set that tick's mass and thrust, so nothing may
run across ticks.

## Diagnosis so far

- Today the drain runs on the main thread inside each physics tick; no resource, feed, tank or engine code uses
  threads (checked 2026-11-10).
- 601-part craft at 1080p medium, vsync off, pad: the whole sim step plus vessel update is about 8 to 9 ms a frame;
  the drain's own share was not measured. Each engine touches few tanks, so the work per item is small and the
  dispatch and join may cost as much as it saves.

## First step when picked up

Profile a burn of `tools/bench/CPU Test 600 v23_5.craft` (`PERIAPSIS_FRAME_PROF=1`, `PERIAPSIS_LAUNCH_STAGE_EVERY=2`)
with a `FrameProfiler` scope around the drain. Under about 1 ms a frame: drop the idea. The result must equal the
single-threaded drain to the bit (fixed order of the sums per tank).
