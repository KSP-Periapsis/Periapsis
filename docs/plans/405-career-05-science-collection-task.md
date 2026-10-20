# 405 task - career 05: experiments, data, transmit and recover

Read `docs/plans/405-career-05-science-collection.md`, `docs/plans/career/05-science-collection.md` (06 for what consumes the events), `docs/plans/career/README.md`, `docs/33-science-data.md`, plans 404, 394, 395, `AGENTS.md`. Branch `405-career-05`. `data/`, `sim/` and the Godot head; no `unity/` edits. Career step 01 is built by another agent: depend on it only through `IScienceLedger` and `IScienceLink`; rebase before merging.

## Blocks

1. Plan, task doc, `docs/33` sections 9 to 12 (census with denominators).
2. `data/Science` modules; `sim/Science` data, state, codec, rules, events.
3. `WorldVessel.ScienceStates` and save; split, dock, rename.
4. Session: actions, run, reset, review, take, store, collect, transfer; dialog queue.
5. Transmit jobs; recover; boarding; lab.
6. Godot dialog, harness scenario.
7. Tests; docs; full `dotnet test` once; guarded squash merge.

## Rules to keep

- Values come from the install data; a number not in the data is `[H]` or `[P]` with a source column in `ScienceTuning`. Never type a table from memory.
- Never compare floats with `==`; licence header on every new file; build `sim/` for all targets and `godot/` before pushing.
- Harness runs use temp saves and settings folders; one Godot launch at a time, every process exits.

## Checklist

- [x] 1 docs
- [x] 2 data and sim types
- [x] 3 world state and save
- [x] 4 session actions
- [x] 5 transmit, recover, boarding, lab
- [x] 6 Godot dialog and harness
- [x] 7 tests, docs, merge
