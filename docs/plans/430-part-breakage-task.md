# 430 task - legs, wheels and solar panels break; engineers repair them

Read `docs/plans/430-part-breakage.md`, `AGENTS.md` (Agent working rules), plans 408, 332, 341, 105, 333. Branch `430-part-breakage`. `sim/`, `data/` and the Godot head; no `unity/` edits.

## Blocks

1. Data: `ModuleWheelDamage` limits on `WheelSpec`.
2. Rules and state: `PartBreakage`, `BrokenParts` through the world and the save.
3. Session: per-step check, `BreakPart`, broken parts out of the contact elements, panels stay broken, repair action and refusals.
4. Godot: `RenderPartSnapshot.Broken`, hidden in `VesselNodes`.
5. Tests, docs, targeted tests, full `dotnet test` once, guarded squash merge.

## Rules to keep

- Limits come from the part configs; behaviour not in the data is `[H]` or an owner item, labelled.
- No editing source files with scripts; build `sim/` for all targets and `godot/` before pushing; harness with `--audio-driver Dummy` and temporary saves.

## Checklist

- [x] 1 data
- [x] 2 rules and state
- [x] 3 session
- [x] 4 Godot
- [x] 5 tests and docs
