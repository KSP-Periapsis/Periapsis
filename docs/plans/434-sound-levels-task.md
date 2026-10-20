# 434 task - sound levels

Read `docs/plans/434-sound-levels.md`, `AGENTS.md` (Agent working rules), plans 315 and 399. Branch `434-sound-levels`. `sim/` and the Godot head; no `unity/` edits.

## Blocks

1. Measure: buses, `SoundMeter`, the probe listener and the `busLevels` report of the `sound` scenario, on the unchanged mix.
2. Fix: head-side distance gain (no Godot boost), ensemble gain, trim, start offsets, limiters.
3. Tests and docs.
4. Targeted tests, full `dotnet test` once, guarded squash merge.

## Checklist

- [x] 1 measure
- [x] 2 fix
- [x] 3 tests and docs
- [ ] 4 full test run and merge
