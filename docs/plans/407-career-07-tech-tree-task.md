# 407 task - career 07: the tech tree and part research

Read `docs/plans/407-career-07-tech-tree.md`, `docs/plans/career/07-tech-tree.md`, `docs/plans/career/README.md`, `docs/34-tech-tree.md`, plans 404 to 406 (`ScienceModeGate`, `IScienceBalance`, the ledger), 317 (the editor's parts grid), `AGENTS.md`. Branch `407-career-07`. `sim/`, `data/` and the Godot head; no `unity/` edits. Career step 01 (plan 402) is built by another agent: depend on it only through the plan 406 seams; if it has landed when you merge, rebase, wire `GameModeRules.HasScience` into `ScienceModeGate` and keep `TechState` in its `CareerState`.

## Blocks

1. Plan, task doc, `docs/34`.
2. `TechTreeCatalogue`, the part fields, the census tests.
3. `TechState`, `TechRules`, `PartAvailability`, `ScienceLedger.TrySpend`.
4. Session wiring, models, save node, resume.
5. Godot: tree canvas and window, icons, store, hub click, editor grid gating and the launch refusal, cheats.
6. Harness `tech`; tests; docs; targeted tests, full `dotnet test` once; guarded squash merge.

## Rules to keep

- Everything decoded comes from the install; behaviour only play shows is `[P]`/`[OBS]` in `docs/34` section 8, never typed from memory.
- Never compare floats with `==`; licence header on every new file; build `sim/` for all targets and `godot/` before pushing.
- Harness runs use temp saves and settings; one Godot launch at a time, every process exits.

## Checklist

- [x] 1 docs
- [x] 2 data and census
- [x] 3 rules and availability
- [x] 4 session, save, resume
- [x] 5 Godot
- [x] 6 harness, tests, docs, merge
