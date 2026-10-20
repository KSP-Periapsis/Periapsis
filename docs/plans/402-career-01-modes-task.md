# 402 task - career 01: game modes and difficulty

Read `docs/plans/402-career-01-modes.md`, `docs/plans/career/01-modes-and-difficulty.md`, `docs/plans/career/README.md`, `AGENTS.md`, plans 344 and 272.

## Blocks

1. `GameModeRules` flag table; `sim/Career` (difficulty, presets, options, texts, state, store); `GameInfo` and `GameFolder`.
2. Rules that take effect: respawn timer, heating, revert and quicksave gates, science multiplier.
3. Godot: New Game mode cards and difficulty page, Load tag, hub and pause mode line, `CareerFiles` fold of science and tech text.
4. Tests (`CareerModes402Tests`), harness `modes`, regression `pause`.
5. Docs, full `dotnet test` once, guarded squash merge.
