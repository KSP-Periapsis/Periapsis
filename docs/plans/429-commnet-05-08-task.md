# 429 task - commnet steps 05 to 08: control, science over the network, overlay and signal UI, difficulty options

Read `docs/plans/429-commnet-05-08.md`, `docs/plans/commnet/05-control-states.md` to `08-difficulty-career.md`, `docs/38-communication-network.md`, plans 425, 428, 405, 402, 386 and `AGENTS.md` (Agent working rules). Branch `429-commnet-05`, worktree under the session scratchpad. Shared `sim/` and `data/` plus `godot/`; Unity is frozen.

## Blocks

1. Options: `CommNetOptions` on `GameDifficulty`, the eight page rows and the group, the texts, `CommNetEnabled` follows the option, the range, DSN, occlusion and extra-stations options applied.
2. Control: `ControlRules`, `ConnectionWatcher`, `CommandModuleData.MinimumCrew`, the state and its gates in the session (throttle hold, staging, translation, groups, nodes), the messages and the event.
3. Science: `IScienceLink.RateScale`, `CommNetScienceLink`, pause and resume, the status text.
4. Overlay and HUD: `SignalDisplay`, `NetworkOverlayModel`, `CommNetTexts`, `CommNetHud`, `NetworkOverlayNow`; `SignalIndicator`, `NetworkOverlay`, the map button, the setting, the facility tooltip.
5. Tests per block; harness phase `network` with a fixture DSN value; screenshots at both window sizes.
6. Docs (38 section 8, commnet README and steps, project plan, godot README); targeted tests, full `dotnet test` once, guarded squash merge.

## Rules to keep

- Every value the install does not hold is a labelled `[H]` or `[P]` with its source and denominator; the DSN powers stay unrecorded (an empty `[none]` row) and the network stays off by default in every mode; nothing typed from memory.
- The words the player reads are the install's dictionary strings at run time; no trademark in project text.
- With the network off the game is exactly as before (tests).
- Build `sim/` for net8.0 and netstandard2.1 and `godot/` before pushing; harness runs use temporary `-saves`, `-content-settings`, `-game-settings` and `--audio-driver Dummy`.

## Checklist

- [x] 1 to 5 (the harness phase passes at 1600 x 900 and 1280 x 720)
- [x] 6 docs and tests
- [ ] merge
