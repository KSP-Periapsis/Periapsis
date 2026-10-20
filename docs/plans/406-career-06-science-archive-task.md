# 406 task - career 06: science points, diminishing returns and the R&D archive

Read `docs/plans/406-career-06-science-archive.md`, `docs/plans/career/06-science-archive.md`, `docs/plans/career/README.md`, `docs/33-science-data.md` (sections 3, 9 to 12), plans 404 and 405, `AGENTS.md`. Branch `406-career-06`. `sim/`, `data/` and the Godot head; no `unity/` edits. Career step 01 (plan 402) is built by another agent: depend on it only through `ScienceModeGate` and `IScienceBalance`; if it has landed when you merge, rebase and wire `GameModeRules.HasScience` and `CareerState.Science` through those seams.

## Blocks

1. Plan, task doc, `docs/33` section 14, tuning rows.
2. `ScienceLedger` (rule, records, codec, revert, preview), the gate and the balance seam.
3. Session wiring, dialog line, messages, save node, resume, revert.
4. Archive model and filters; the research building's action.
5. Godot: archive window, store, HUD row, hub click; harness `archive` script and the hub step.
6. Tests; docs; targeted tests, full `dotnet test` once; guarded squash merge.

## Rules to keep

- Values come from the install data; the combination of them is `[P]` with a row in `ScienceTuning.Sources`. Never type a table from memory.
- Never compare floats with `==`; licence header on every new file; build `sim/` for all targets and `godot/` before pushing.
- Harness runs use temp saves and settings folders; one Godot launch at a time, every process exits.

## Checklist

- [x] 1 docs
- [x] 2 ledger
- [x] 3 session, save, revert
- [x] 4 archive model, hub action
- [x] 5 Godot and harness
- [x] 6 tests, docs, merge
