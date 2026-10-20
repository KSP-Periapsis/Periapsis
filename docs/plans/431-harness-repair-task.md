# 431 task - harness repair

Done: the table of `431-harness-repair.md`. Godot head only (no `sim/`, `data/` or `unity/` change); each fixed scenario was run to a pass on the rebased tree (`modes`, `science`, `tech`, `editor`, `editor-actiongroups`, `editor-staging`, `editor-links`, `editor-catalogue`, `deploy-debug`, `manoeuvre`, `eva`, `tracking`), the rest earlier in the sweep with the same check code. Open: `tour` and the `report` exit segfault (both in `known-bugs.md`), the nose cones (known), `editor-perf` needs the benchmark craft.

Run each scenario as in `godot/README.md` with `--audio-driver Dummy`, a fresh `-saves` folder, `-content-settings` and `-game-settings` in a temp folder and `PERIAPSIS_QUALITY=0` (leave it unset for `settings`, which tests the stored preset). `asymmetric-physics` takes no `-craft`; `messages` needs `Ariane 5.craft`; `iva` a small crewed craft.
