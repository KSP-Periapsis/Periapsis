# 417 task - career 03: facility levels, upgrades and limits

Read `docs/plans/417-career-03-facilities.md`, `docs/plans/career/03-facilities.md`, `docs/plans/career/README.md`, plans 310, 402, 407, 408, 412, 415, 252, 262, 275, 289, 346, `docs/17-ksc-facility-data.md` section 5, `AGENTS.md` (Agent working rules). Branch `417-career-03`, worktree under the session scratchpad. Shared `sim/` and `data/` plus `godot/`; Unity is frozen.

## Blocks

1. Plan and task doc.
2. Data: per-level price and tooltip tags from the facility component; corpus test.
3. Rules in `sim/Career`: buildings, limits, table, prices, levels and upgrades, craft limit rules; `CareerState` levels.
4. Session: gates (EVA, flags, nodes, patched conics, hire capacity, research limit, launch), hooks, runway strip and its bootstrap wiring.
5. Godot: per-node levels in `SpaceCentreNodes` with refresh, re-anchor and collision rebuild; hub right click, hover level, info panel; editor limits line, hard stop, launch refusal, action groups; map gates; debug cheat.
6. Tests, harness scenario `facilities`, docs (career README, known-bugs, godot README, project plan, observations).
7. Targeted tests, full `dotnet test` once, guarded squash merge.

## Rules to keep

- Prices and tooltip stats come from the install at run time; every limit figure is an owner observation in `FacilityLimitsTable` (source column) and none is typed from memory; no trademarks in project text; the harness's fixture is labelled as invented.
- Career only has levels, limits and upgrades; sandbox and science keep the stored tier and no limit. Mode checks go through `GameModeRules`.
- A level-3 game launches from the runway exactly as before (the measured strip); lower levels use the markers' strip.
- Never compare floats with `==`; licence header on every new file; build `sim/` for net8.0 and netstandard2.1 and `godot/` before pushing.
- Harness runs use temporary `-saves`, `-content-settings`, `-game-settings`, low quality, one launch at a time.

## Checklist

- [x] 1 docs
- [x] 2 data
- [x] 3 rules
- [x] 4 session
- [x] 5 Godot
- [x] 6 tests, harness, docs
- [ ] 7 merge
