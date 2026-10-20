# 408 task - career 11: crew experience, levels, hiring and what a level opens

Read `docs/plans/408-career-11-crew.md`, `docs/plans/career/11-crew.md`, `docs/plans/career/README.md`, `docs/35-crew-experience.md`, plans 395, 402 and 344, `AGENTS.md`. Branch `408-career-11`. `sim/`, `data/` and the Godot head; no `unity/` edits.

## Blocks

1. Plan, task doc, `docs/35`, the stub `plans/backlog/part-breakage.md`.
2. Data: `TraitCatalogue`, `SasServiceData`; census tests.
3. Rules: experience, flight log, traits, hiring; difficulty options and the mode rule.
4. Session: recorder, recovery crediting, level gates, repack, scientist bonus, stability assist rule, hiring.
5. Godot: Astronaut Complex window and hub click, level stars everywhere the crew is listed, SAS greying, `career.json` link.
6. Tests, docs, targeted tests, full `dotnet test` once, guarded squash merge.

## Rules to keep

- Experience values are `[P]` from the wiki page named in `docs/35`, summarised, never copied; nothing from decompiled code; no trademarks in project text (body names come from the data at run time).
- Never compare floats with `==`; licence header on every new file; build `sim/` for all targets and `godot/` before pushing.
- Harness runs use temp saves and settings; one Godot launch at a time, every process exits.

## Checklist

- [x] 1 docs
- [x] 2 data and census
- [x] 3 rules
- [x] 4 session
- [x] 5 Godot
- [x] 6 tests, docs, merge
