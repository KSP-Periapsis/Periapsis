# 1487 task

1. Measure first (plan section 1): `pad-idle`, `launch`, `map`, `editor-perf`, `tour`, rank scopes by ms a frame, in a baseline worktree of `origin/main` and in the branch.
2. `EditorCamera.Pose`: skip the wall casts and the transform write while the pose key (target, yaw, pitch, distance, hall, `UseWalls`, tree membership) is unchanged and the camera is not easing (or
   its easing arrived within 0.1 mm); free view clears the key.
3. `Boot.PoseNodes`: pose the vessel five times a second (with the missed time) while the map is active; every frame otherwise.
4. `DemoFreePlaySession.ThermalReadoutsVersion` (counts every write of the readouts); `Boot` heat and ablator maps refilled in place only when the version or the session changed.
5. `NavballView`: write the ball basis and markers only on change; the viewport draws once on a change, a resize, a map swap, and once a second.
6. `LaunchClampNodes`: back off a failed ground probe (half a second, or at once when the clamp moved); `WaitingForGround`. `VesselNodes`: skip the test of an unfolded or waiting clamp that did not move.
7. `VesselNodes`: keep the holders it hid in a set instead of reading `Visible` of every holder each frame.
8. Profile scopes `pn.*`, `vn.clamp-tested`.
9. Tests: `ThermalReadoutsVersionTests` (version stands still without a step; a cache rebuilt on the version equals a fresh rebuild after every step).
10. `docs/00-project-plan.md`, plan Outcome with the before and after table.

Acceptance: quick tier green with two `Passed!` lines, 0 new warnings, harness `editor-camera`, `editor`, `map`, `hud-layout`, `launch`, `heat` exit 0, the before and after table in the plan.
