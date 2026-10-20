# 425 task - commnet steps 01 and 02: antenna power and ground stations

Read `docs/plans/425-commnet-01-02.md`, `docs/plans/commnet/01-antenna-data.md`, `docs/plans/commnet/02-ground-stations.md`, `docs/38-communication-network.md` and `AGENTS.md` (Agent working rules). Branch `425-commnet-01`, worktree under the session scratchpad. Shared `data/` and `sim/` plus `godot/`; Unity is frozen.

## Blocks

1. Plan and task doc.
2. Data: the five transmitter keys, `UnreadTransmitterKeys`, `GroundStationCatalogue`.
3. Rules: antenna definition, units, tuning table, combination, vessel summary, stations, DSN rules.
4. Session surface, bootstrap hook, debug readout and the debug window section.
5. Tests: corpus counts, combination of several antennas, DSN by level, stations.
6. Docs (37, commnet README, project plan, godot README); targeted tests, full `dotnet test` once, guarded squash merge.

## Rules to keep

- Nothing typed from memory: install values come from the install, every other value is a labelled `[H]` in `CommNetTuning` or not recorded (the DSN powers).
- No trademark in project text: the install's station names are read at run time and never written into code or docs.
- Test fixtures for DSN levels are labelled fixtures, not game figures.
- Build `sim/` for net8.0 and netstandard2.1 and `godot/` before pushing.

## Checklist

- [x] 1 to 5
- [x] 6 docs and tests
- [ ] merge
