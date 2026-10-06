---
name: review-plan
description: Review a plan's implementation (e.g. "review 075") by testing it live in Unity via the MCP tools and PeriapsisHarness, expanding the harness where it falls short, fixing any bugs found, and looping until satisfied. Use when the owner says "review NNN", "test NNN in unity", or invokes /review-plan.
---

# Review a plan in Unity

The argument is a plan number (`NNN`). If none is given, take it from the current branch name
(`NNN-<slug>`, memory: branch name has the plan number).

This skill authorises editing code and the harness. It does **not** authorise committing: leave everything
uncommitted (finishing is `/finish-plan`'s job).

## 1. Understand what should work

- Read `docs/plans/NNN-*.md` and `docs/plans/NNN-*-task.md`: goals, acceptance criteria, task blocks.
- `git diff main --stat` plus `git status --short` to see what was actually changed.
- Write down a checklist of concrete, observable behaviours to verify — one per acceptance criterion, plus
  obvious edge cases (save/load round-trip, undo, empty/invalid input, interaction with earlier plans).

## 2. Check the static baseline

- `dotnet test` on `tests/Periapsis.Sim.Tests`. Must be green before testing live.
- If `sim/` or `data/` changed: run `unity/sync-plugins.ps1` (memory: unity plugin sync).
- Read the diff for obvious bugs. Note suspicions; confirm them live rather than trusting a reading.

## 3. Test live in Unity

Load the Unity MCP tools with ToolSearch (`unity-mcp`). If the bridge is not connected, say so and stop —
do not hand testing back to the owner (memory: use the harness).

- Drive real scenarios through `PeriapsisHarness` (`unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs`),
  not ad-hoc `Debug.Log`. RunCommand cannot see `Periapsis.Sim` or use reflection, so measurements belong
  in the harness (memory: RunCommand limits, live-loop harness).
- Use `Unity_ReadConsole` / `Unity_GetConsoleLogs` for errors and harness output, and camera/scene capture
  to check visuals and UI (memory: UI style lives in the kit).
- For every checklist item record: what was done, what was measured, pass/fail.

### When the harness is lacking

If a checklist item can't be exercised or measured with the existing harness, **extend the harness** —
add a focused scenario/command for it, in the style of the existing ones. Harness additions are part of the
deliverable, not throwaway.

## 4. Fix and loop

For each bug found:

1. Reproduce it with a harness scenario (or a sim unit test if it is pure sim logic).
2. Fix the root cause. Add/extend a test in `tests/` when the bug is in sim code.
3. Re-run `dotnet test`, sync plugins if needed, and re-run the **whole** checklist live — not just the
   fixed item (memory: run the acceptance test before accepting).

Out-of-scope issues: triage per memory (fix-now / known-bugs / separate plan) and say where each went.

Repeat steps 3–4 until every checklist item passes and a full pass finds nothing new. Stop and ask only if
blocked on a decision that is genuinely the owner's (e.g. the plan's intended behaviour is ambiguous).

## 5. Report

- The checklist with final pass/fail and the evidence (numbers, logs, screenshots).
- Bugs found and fixed, each with cause and fix location.
- Harness extensions added.
- Anything left open, and where it was recorded.
- State that changes are uncommitted and ready for `/finish-plan`.
