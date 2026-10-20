# 415 task - career 02: funds, costs, launch charge, recovery value and summary

Read `docs/plans/415-career-02-funds.md`, `docs/plans/career/02-funds.md`, `docs/plans/career/README.md`, plans 402, 405, 406, 407, 408, 412, 334, 363, 411, `AGENTS.md` (Agent working rules). Branch `415-career-02`, worktree under the session scratchpad. Shared `sim/` and `data/` plus `godot/`; Unity is frozen.

## Blocks

1. Plan and task doc.
2. Rules in `sim/Career`: part and craft cost, funds account, recovery rules, tuning table; unit costs from the install.
3. Session: funds, launch charge and refusal, revert, recovery value and summary, entry purchase, bootstrap wiring.
4. Godot: editor cost line and funds, part tooltip and window cost, hub launch check, recovery summary window, tracking station and pause menu, entry purchase button, `CrewCareerLink`.
5. Tests, harness scenario, docs (career README, project plan).
6. Targeted tests, full `dotnet test` once, guarded squash merge.

## Rules to keep

- Costs come from the part cfgs and resource definitions at run time; every other number is in `FundsTuning` with a Source column and `[H]`/`[P]`; nothing typed from memory as a fact; no trademarks in project text.
- Career only: sandbox and science never show or spend funds. Mode checks go through `GameModeRules`.
- Never compare floats with `==`; licence header on every new file; build `sim/` for net8.0 and netstandard2.1 and `godot/` before pushing.
- Harness runs use temporary `-saves`, `-content-settings`, `-game-settings`, low quality, one launch at a time.

## Checklist

- [x] 1 docs
- [x] 2 rules
- [x] 3 session
- [x] 4 Godot
- [x] 5 tests, harness, docs
- [x] 6 merge
