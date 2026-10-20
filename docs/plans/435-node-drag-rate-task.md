# 435 - Task

Branch `435-node-drag-rate`, worktree under the session scratchpad. Plan: `435-node-drag-rate.md`. Done; the steps as carried out:

1. Measure the Δv-handle drag in the `manoeuvre` harness (`PERIAPSIS_DV_DRAG_DIRECT=1`) with `PERIAPSIS_FRAME_PROF=1`: `map.landing` is the cost.
2. `ManoeuvreDragActive`; landing aids, CA and node crosses wait for the release; preview cost tracked apart; budget a quarter of the frame at least.
3. Paused burn; `burnbands` throttle-cut step.
4. Captured patch arc to its periapsis; planet orbit hidden in its local view.
5. `MapTargetApproaches`, surface distance, encounter rule, planned-path CA.
6. Hyperbolic node placement with an exit time; refusal toast.
7. `Plan435Tests`; `dotnet test` (Sim tests) once; builds of `sim/` (net8.0 and netstandard2.1) and `godot/`.
