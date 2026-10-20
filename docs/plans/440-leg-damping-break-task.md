# 440 task - leg damping, break limits and broken look

Read `docs/plans/440-leg-damping-break.md`, `AGENTS.md` (Agent working rules), plans 430, 105, 341. Branch `435-leg-damping`. `sim/`, `data/` and the Godot head; no `unity/` edits.

## Blocks

1. Sim: cap a leg's damper force at a share of its rated load.
2. Data: parse `undamagedTransformName`.
3. Godot: broken leg or wheel keeps its mount and shows the broken look.
4. Tests (`LegLanding440Tests`), docs, targeted tests, full `dotnet test` once, guarded squash merge.

## Checklist

- [x] 1 sim
- [x] 2 data
- [x] 3 Godot
- [x] 4 tests and docs
