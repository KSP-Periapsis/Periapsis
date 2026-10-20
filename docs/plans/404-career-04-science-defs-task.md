# 404 task - career 04: science definitions, situations and subjects

Read `docs/plans/404-career-04-science-defs.md`, `docs/plans/career/04-science-definitions.md` (and 05-07 for what will consume this), `docs/plans/career/README.md`, `AGENTS.md`, `docs/15-celestial-body-data.md` sections 8 and 11, `docs/14` 7.22, plan 343. Branch `404-career-04`. `data/` and `sim/` plus a small Godot debug row; no `unity/` edits. Career step 01 is being built by another agent: do not read or touch `GameInfo`, `GameModeRules` or any `CareerState`; keep the debug window edit to one new section.

## Blocks

1. `docs/33-science-data.md` and the census; `data/Science`: catalogue, body block reader, part modules.
2. `sim/Science`: situation, tracker with hysteresis, subject, tuning, body table.
3. Session: `DemoFreePlaySession.Science.cs`, bootstrap load.
4. Debug window rows.
5. Tests (data corpus, sim rules, session spots), harness readout.
6. Docs, full `dotnet test` once, guarded squash merge.

## Rules to keep

- Values come from the install bytes, read at run time. A number not in the data (the hysteresis band) is `[H]` in `ScienceTuning`. Body names appear only as data literals.
- Never compare floats with `==`; every new source file has the licence header.
- Build `sim/` for all targets and `godot/` before pushing.

## Checklist

- [x] 1 data
- [x] 2 sim rules
- [x] 3 session
- [x] 4 debug window
- [x] 5 tests, harness
- [x] 6 docs, merge
