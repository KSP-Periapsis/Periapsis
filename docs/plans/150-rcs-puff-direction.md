# 150-rcs-puff-direction.md — RCS puffs point out of the nozzle, and the harness can see them

**Status:** DONE (2026-10-10). Small fix plus harness; closes plan 029's two puff boxes and the fade box.
**Branch:** `150-rcs-puff-direction`
**Fixes:** known-bugs "Plan acceptance boxes left unchecked" (the 029 puff boxes; the translation flight-feel box stays).

## Why

Plan 029's live boxes for the RCS smoke puffs were never ticked, and plan 148 had just changed every block's nozzle
directions. Reading `RcsThrusterVisualizer.UpdatePuffTransform`: the line ran from the nozzle along
`RcsThruster.Direction`, which is where the nozzle *pushes the craft* — so every puff pointed back into the craft.

## Change

- `RcsThrusterVisualizer`: the puff runs from the nozzle **against** the push direction (the exhaust side).
  `DescribePuffs()` lists live puffs (thruster index, age, duty, world start/end).
- Harness: `DescribeRcsPuffs()`, and `SetTranslateInputs(right, up, forward)` / `ReleaseTranslateInputs()` that hold
  translation in the *live* loop (the host applies them after reading the keyboard), so frames render while firing.
  `RcsRotationDrift` steps synchronously and cannot be used to look at puffs; a held roll stops firing once the rate
  is reached.

## Outcome (PeriapsisHarness over MCP, `Kerbal 2`, 100 km orbit, RCS on, `SetTranslateInputs(1, 0, 0)`)

- **24 puffs live** for 24 firing thrusters (before: the loop drew them, but along the push).
- Each puff leaves its block outward: e.g. block at world (1.18, 0.93, −0.63): nozzle [10] at +x of it, exhaust to
  (1.76, 0.93, −0.47); nozzle [11] at −x, exhaust to (0.61, 0.93, −0.80); nozzle [8] offset (0, +0.06, +0.05),
  exhaust along (−0.09, +0.35, +0.34).
- Released: firing 0, **0 puffs** at the next read (lifetime 0.3 s).
- Not done: a screenshot (`Unity_Camera_Capture` failed to render in play mode); the 029 "translation flight feel"
  box needs a person flying.
- Unity tip recorded: compile errors from `AssetDatabase.Refresh` did not show in `Unity_ReadConsole`; the Editor log
  (`%LOCALAPPDATA%/Unity/Editor/Editor.log`, `error CS`) and the `Library/ScriptAssemblies/Assembly-CSharp.dll`
  timestamp did.
