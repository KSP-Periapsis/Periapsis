# 1538 task

1. Measure `-harness launch` on `tools/bench/CPU Test 600 v23_5.craft` with `PERIAPSIS_LAUNCH_STAGE_EVERY=2 PERIAPSIS_ASYNC_ANALYSIS=1 PERIAPSIS_FRAME_PROF=alloc PERIAPSIS_QUALITY=0` on a baseline worktree of `origin/main`.
2. `StageStack.BuildStageStack`: the per-stage grouping of the part list kept per list (`GroupByStage`, a `ConditionalWeakTable` keyed by the list, validated against the catalogue and copies of the decoupler and parachute name sets); the lit and burning counts read live; `BuildIconGroups` without a dictionary, LINQ or closures (first-seen order, stable insertion sort by kind). `DemoFreePlaySession`: the parachute name set built once per table.
3. `VesselCollisionShape.PartBoxes`: the list sized once. `DemoFreePlaySession.CollisionBoxesOf`: the last four (part list, attitude bits) answers kept, so the primary's boxes are built once for all the pieces in reach of it in a step.
4. Test: `StageStackGroupingTests` (a reused list follows the lit and burning sets; an equal fresh name set gives the same rows and a changed one is not served stale; icon group order).
5. Measure after, in turn with the baseline: allocation, ms, GC counts; launch distances identical to the baseline to every printed digit.

Acceptance: quick tier two `Passed!` lines, targeted install-backed classes green, 0 new warnings, launch distances unchanged.
