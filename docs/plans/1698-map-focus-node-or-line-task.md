# Task 1698: map focus on a manoeuvre node or a point of an orbit line

- [x] `sim/Presentation/MapFocusModel.cs`: point offset from its attractor, node origin from a marker, node focus holds, removal drops the focus.
- [x] `tests/Periapsis.Sim.Tests/MapFocusModelTests.cs`: 15 cases.
- [x] `ManoeuvreEditor`: the path hit's inertial point and attractor passed to `PathClicked`.
- [x] `NodeContextMenu` and `PathContextMenu`: Focus here buttons.
- [x] `MapView`: node and point focus, sync on removal, caption, clears on every other focus.
- [x] Strings in seven languages (`data/Strings/*.cfg`).
- [x] Harness `focushere` phase (`MapCheck.FocusHere.cs`), 0 failures.
- [x] Godot build 0 warnings.
- [x] Quick tier (two `Passed!` lines: Data 1,346 of 1,346; Sim 6,144 of 6,145).
- [ ] Squash-merge to main from a fresh worktree on origin/main; diff-stat lists only these files; push.
- [ ] Merge origin/main into `experimental-native-modssupport`; build sim and godot; push.
- [ ] Remove worktrees, temp folders and local branches.
