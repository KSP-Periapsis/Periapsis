# 428 task - commnet steps 03 and 04: link graph and occlusion

Read `docs/plans/428-commnet-03-04.md`, `docs/plans/commnet/03-link-graph.md`, `04-occlusion.md`, `docs/38-communication-network.md` and `AGENTS.md` (Agent working rules). Branch `428-commnet-03`, worktree under the session scratchpad. Shared `sim/` plus `godot/`; Unity is frozen.

## Blocks

1. Item 0: the four EVA tests that measure the plain hatch exit switch the ladder start off.
2. Plan and task doc.
3. Rules: `LinkMath`, `Occlusion`, `CommNetwork` (solve, paths, groups, hysteresis memory), tuning rows.
4. Session: nodes, cadence, `CommNetNow`, readout lines, step hook (off by default).
5. Tests: two-vessel and relay scenarios, occlusion table, moon and orbit geometry, signal along a path, hysteresis, session.
6. Docs (38 section 7, commnet README and steps, project plan, godot README); targeted tests, full `dotnet test` once, guarded squash merge.

## Rules to keep

- Every formula is a labelled `[H]` in `CommNetTuning`; nothing typed from memory; the DSN powers stay unrecorded.
- No trademark in project text; body and station names are read at run time.
- Build `sim/` for net8.0 and netstandard2.1 and `godot/` before pushing.

## Checklist

- [x] 1 to 5
- [x] 6 docs and tests
- [ ] merge
