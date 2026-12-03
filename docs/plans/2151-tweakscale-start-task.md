# Task 2151: TweakScale start-up throws and window

Plan: `2151-tweakscale-start.md`. Owner approved implementing ("continue fixing" the mod-support gaps), 2026-12-03.

1. Branch `2151-tweakscale-start` from `origin/main`, worktree `C:\tmp\w2151-tweakscale`.
2. Reproduce with the standard list: `-harness launch` and `-harness editor-stack` (own copy of the modded install, temporary saves and settings).
3. Trace why `scaler` is null (mod IL via `docs/analysis-tools/modil`); fix in the host or stand-ins if it still happens.
4. Add a modhost test (`TweakScaleFromDllTests`) for the start, update, scaler and window.
5. Delete the known-bugs entry if fixed; update the TweakScale row of `ModCompatibilityNotes.cs` and regenerate `docs/43-mod-compatibility.md`.
6. Quick tier, targeted tests, build `godot/`, 0 new warnings; commit, no push.
