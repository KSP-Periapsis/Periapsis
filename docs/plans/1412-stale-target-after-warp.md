# Plan 1412 - The target is left behind after a time warp

**Fixes:** owner report 2026-11-02: after a time warp the target readout aims at something old ("within 300 m of my target and it says 13.4 km away"; closest approach "5 m in 2 s" at 13 km; clearing and re-targeting did not help; switching vessel did).

## Problem

A vessel inside the physics bubble (350 m in orbit) is held as a live `PhysicsState` in `_unpacked`, stepped by `MaintainNearbyPhysics`, which runs only on the powered path. A rails-only step (warp of 10x and more) advances the world's records but never stepped or dropped `_unpacked`, so the neighbour's live state stayed at the pose it had when the warp began. `PositionOf` prefers a live state over the record, so `TryGetTargetRelativeMotion` (HUD distance, navball markers, target view, holds) read a vessel frozen at the pre-warp pose against a primary that had moved on: 22 km in the test for a true 32 m (100x, 40 steps), 1,400 km at 10,000x. A vessel switch rebuilt everything from the records, which is why it "fixed itself". Re-targeting could not: the target binding was fine, the state it read was stale. The earlier plans' "left behind" entries (096, 099) are different causes.

## Fix

At the start of a rails-only step the unpacked neighbours go back to their records (written back every physics step, so current), except rolling craft, which `HoldRollingCraft` already handles. They unpack again from their record when physics resumes within range. `DemoFreePlaySession.cs`, `StepCore`, rails branch.

## Tests

`tests/Periapsis.Sim.Tests/TargetAfterWarpTests.cs` (4): the readout against the neighbour's untouched two-body orbit at every warp step and after returning to 1x (100x and 10,000x), the drawn pose of the neighbour, and the closest approach after a warp. Before the fix the two readout cases failed (22,428 m and 1,400,289 m against 32 m and 2,697 m).

## Outcome: the owner's save (checked 2026-11-02, a copy of the quicksave)

The quicksave (UT 1085494.6, lander and station about the small moon, 160.6 and 159.5 km SMA, 26 m apart, 0.92 m/s) was resumed through `FlightSessionBootstrap` + `FlightResume.Apply`, the lander controlled, the station targeted, then 1x, 10x, 100x, 1000x and back to 1x. At every step the true separation (both stored orbits propagated two-body), the target readout, the HUD distance and the drawn neighbour distance agreed to 0.1 m (28.2 to 622.9 m over 674 s; relative speed 0.92 to 0.82 m/s). The same run with the station moved to 300 m ahead of the lander and closing at 3 m/s (the owner's description) agreed the same way (294.0 m at 2 s, 89.7 m after 100x, 516.6 m after 1000x), and its closest approach read 0.0 m in 97.8 s at the start (300 m / 3 m/s), counting down correctly through the warp. Nothing disagreed, so no code change. "5 m in 2 s" is not a separate defect: the approach search reads the two stored orbits, which were never stale, so it was right while the readout (frozen neighbour pose) was the wrong number.

## Not covered

A vessel on rails (outside the bubble) was never affected. Docking-port targets read the same state and are fixed by the same change.
