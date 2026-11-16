# Plan 1724: map view vessel path rebuilt on the frame (OrbitLines.Sample)

**Source:** known-bugs entry "Map view: `OrbitLines.Sample` costs 1 to 2 ms a frame on a suborbital flight" (branch `experimental-native-modssupport`, from plan 1722).

## Goal

The map view costs less per frame while a craft burns with the map open, and the lines are drawn the same way.

## Problem

With the map open during a launch (`-harness physics-rate -rate-script launch -rate-map 1`), `map.sample` (`OrbitLines.Sample`) was the largest map-view scope left after plan 1722. Baseline (origin/main, stock install, 2 runs): 1.43 and 2.23 ms a frame, about 37 % of the process time.

Cause, from a temporary per-scope split in the branch (not committed): the vessel path is rebuilt by `ForwardOrbitPath.Sample` in `OrbitLines.GetVesselPath` about 18 times a second while the craft burns (the 50 ms rebuild interval), each rebuild about 4.3 ms on the main thread. That is 0.70 ms of the 0.76 ms the split measured per frame. The body orbits (`ols.bodies`) cost 0.02 ms and the rest of the vessel work is cheap.

## Solution

- The rebuild of a path that is already drawn runs on a worker thread (`System.Threading.Tasks.Task.Run`). It is started with copies taken on the main thread: the body list, the body places and velocities, and the universal time. The vessel's elements are immutable (`RailsVessel`).
- While the worker builds, the line keeps the path it has. When the worker finishes, its result is installed with the inputs it was started with (its elements, attractor, sample count and time), so the cache's own checks still hold.
- The first path of a vessel, and any rebuild where the drawn path no longer covers the present, is still built at once on the frame. So no line is missing, and a path never stops covering the craft.
- Coasting is unchanged: a cached path that matches is served as before and starts no rebuild.
- The rebuild interval (about 20 Hz) and the burning resolution (256 samples) are unchanged. The result lags by at most one rebuild interval, which is about one or two frames at the frame rates measured.
- The worker option is a property of `OrbitLines` (`RebuildOnWorker`), default off, so the sim's answers and the sim tests are unchanged. The map view turns it on.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Presentation/OrbitLines.cs` | Modify | Worker rebuild of a drawn vessel path (`RebuildOnWorker`, `StartRebuild`, `Install`, `PendingVesselPath`) |
| `godot/Scripts/Map/MapView.cs` | Modify | The map's `OrbitLines` turns the worker rebuild on |
| `docs/plans/1724-map-sample-cache.md` | New | This plan |
| `docs/plans/1724-map-sample-cache-task.md` | New | Measurements and checks |
| `docs/plans/known-bugs.md` | Modify (on the experimental branch only) | The entry is solved and deleted there |

## Implementation Order

1. `OrbitLines`: the pending state, the worker start with snapshots, and the install of a finished result.
2. `MapView`: turn the option on.
3. Measure and check (task doc).

## Verification

- **Performance:** `map.sample` per frame in the launch harness, baseline against branch, alternating runs (task doc).
- **Regression:** the orbit line tests (`OrbitLines`, map and manoeuvre classes) and the quick tier of `Periapsis.Sim.Tests`; `-harness map -site orbit` passes.
- **Visual:** the map screenshot of the launch with the map open shows the same path and pills as the baseline.
