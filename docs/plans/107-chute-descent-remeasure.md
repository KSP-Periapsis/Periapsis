# 107-chute-descent-remeasure.md — Re-measure the chute descent in flight

**Status:** DONE (2026-10-10). Harness `ChuteDescentReport`; the flight-vs-test drag gap of the known-bugs entry is gone.
**Branch:** `107-chute-descent-gap`
**Narrows:** known-bugs "Chute landing speed too high".

## Goal

Know what a pod under one Mk16 actually lands at in flight today, with an instrument the next attempt can reuse.

## Problem

The known-bugs entry records 7.2 m/s in flight (owner, 2026-09-27) against 6.52 m/s in `DescentRateTests`, a ~1.22×
drag gap between the flight path and the test, and 5.2 m/s in the original. The flight figure predates plans 093
(part scale), 095 (rest rule), 101 (renderer presence) and 105/106 (hull contact).

## Solution

`PeriapsisHarness.ChuteDescentReport(height, maxSeconds, everySeconds, dt)`: drop the primary from `height` beside the
pad (`DropTest`), stage once, step the sim, report radar altitude and surface speed over time and at 100 m and 10 m.

## Outcome

`unity/Temp/podchute.craft` (the `DescentRateTests` craft: `mk1pod_v2` + `parachuteSingle`), dropped from 2,500 m,
staged at once, two runs identical:

| Point | Surface speed |
|---|---|
| t = 20 s, 986 m (chute opening) | 121 m/s |
| 633 m | 6.90 m/s |
| 100 m | **6.72 m/s** |
| 10 m | **6.70 m/s** |

The flight figure is now 6.70 m/s against the test's 6.52 m/s at a fixed 1.225 kg/m³. Density at 10–100 m (≈ 1.213)
accounts for ~0.5 %; the remaining ~2.5 % in speed (~5 % in drag) is consistent with the pod and chute occluding each
other in flight, which the test's empty occlusion maps leave out. The 1.22× flight-vs-test gap of the entry is gone,
likely closed by the part-scale and rest-rule plans; it was not bisected. The gap to the original's 5.2 m/s (29 %)
remains, and its leading candidate (drag-cube face mapping, `docs/09` Q5a) still needs a reference measurement.
