# 1504 task

1. Profile `-harness launch` with the 601-part craft under `PERIAPSIS_FRAME_PROF=alloc` (`PERIAPSIS_QUALITY=0`, no cap); put temporary laps inside `PoweredPhysics.StepWithThrusterAttitude` and the thruster-group
   block of `StepPowered` to find the allocating sites (removed again before the commit).
2. `ResourceInventory`: `DrainInto` (drain into an array the caller owns, one comparer and one order list per thread), `Drain(.., HashSet<int>)` through it, `DrainBatch` (one copy for many group drains,
   the source returned when nothing was taken). `PoweredPhysics`: both per-group drain loops through `DrainBatch`.
3. `ActiveEngines.BuildThrusterGroups`: per-thread memo of six answers keyed by the equal inputs (part list reference and count, catalogue, decoupler set, activated set, limits, modes, densities,
   flame-outs, tank owners and resource names); the former body becomes `BuildThrusterGroupsUncached`.
4. `SimPresentationAdapter.BuildRenderParts`: the last list kept in `StaticParts.Memo` with copies of the per-frame inputs; equal inputs give the same list.
5. `EngineModes.TryReadMultiMode` once per part definition; `StageWalk.CollectDescendants` once per list and parent.
6. Tests: `DrainBatchTests`, `ThrusterGroupMemoTests`, `RenderPartsMemoTests` (each pooled or kept path equals a fresh computation and a changed input is never served stale).
7. Measure before (worktree of `origin/main`) and after in turn: allocation, `session-step`, `hud-update`, `capture-frame`, GC counts. Plan Outcome and `docs/00-project-plan.md`.

Acceptance: quick tier green with two `Passed!` lines, targeted install-backed classes green, 0 new warnings, harness `launch`, `staging`, `fuel-flow` exit 0, the before and after table in the plan.
