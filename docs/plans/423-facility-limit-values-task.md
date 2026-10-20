# 423 task - facility limit values

Read `docs/plans/423-facility-limit-values.md`, `docs/plans/417-career-03-facilities.md`, `AGENTS.md` (Agent working rules). Branch `423-facility-limits`, worktree under the session scratchpad. Shared `sim/` plus `godot/`; Unity is frozen.

## Blocks

1. Plan and task doc.
2. Table figures `[P]` with the wiki page as source; `unlimited` in a limits text overrides the default.
3. `customActionGroups` key; nodes gated by mission control; difficulty price multiplier.
4. Editor gates (assigning, custom groups), harness fixture adjusted.
5. Tests; docs (17, QUEUE, 417, project plan).
6. Targeted tests, full `dotnet test` once, guarded squash merge.

## Rules to keep

- Every row cites its source; nothing typed from memory; EVA at level 1 stays an owner observation.
- Prices are the install's; the multiplier is the difficulty's. Build `sim/` for net8.0 and netstandard2.1 and `godot/` before pushing.

## Checklist

- [x] 1 to 5
- [ ] 6 merge
