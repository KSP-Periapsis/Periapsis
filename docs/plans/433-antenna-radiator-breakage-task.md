# 433 task - antennas and radiators break and are repaired; repair levels

Read `docs/plans/433-antenna-radiator-breakage.md`, `AGENTS.md` (Agent working rules), plans 430, 332, 408, 425/428/429. Branch `433-antenna-breakage`. `sim/` and the Godot head; no `unity/` edits.

## Blocks

1. Kinds and levels: `BreakableKind`, `CrewTraits`.
2. Session: air path breaks antennas and radiators in place, repair gates, antenna power and radiator draw stop when broken.
3. Tests and docs (`35`, `00-project-plan`, plans 408 and 430).
4. Targeted tests, full `dotnet test` once, guarded squash merge.

## Checklist

- [x] 1 kinds and levels
- [x] 2 session
- [x] 3 tests and docs
- [ ] 4 full test run and merge
