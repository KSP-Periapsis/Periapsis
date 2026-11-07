# Task 1541: harness without `--`, and a sweep after plans 1516 to 1540

1. `BootRouting.HarnessBeforeSeparator` plus the guard at the top of `BootFlow._Ready` (window hidden, error, exit 2); test in `BootRouting272Tests`; run `-harness selftest` with and without `--`.
2. Run each harness scenario once on the stock install (one Godot at a time, `--audio-driver Dummy --max-fps 30`, `PERIAPSIS_QUALITY=0`, temporary `-out/-saves/-content-settings/-game-settings`); re-run every failure on a worktree of `48618c36`.
3. Measure the launch distances at `-physics-hz` 30, 60, 120; update `orchestrator-guide.md`.
4. Fix small, clear regressions (`input`: stale check); list the rest in `known-bugs.md` with numbers.

Acceptance: quick tier green, 0 new warnings, `-harness input` exit 0.
