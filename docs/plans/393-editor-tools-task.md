# 393 task: editor undo and redo, Re-root, whole-craft move, hover outline, revert keeps the name

Read `docs/plans/393-editor-tools.md`, AGENTS.md and plans 276, 309, 324, 335, 353, 375, 380, 390. Branch `393-editor-tools`. Shared `sim/` and the Godot head (Unity frozen).

1. Sim: `EditorDraftState` and `EditorDraftHistory`, `ReRoot`/`WhyNotRoot`, `MoveWholeCraft`, `SaveTo`, `RevertRule.EditorShipName`/`EditorSavedPath`; tests `EditorTools393Tests`.
2. Godot: history and keys, Re-root tool and click, whole-craft grip with the hall and floor clamp, hover outline, saved name and file through Launch and Revert.
3. Harness: `editor-tools` (hover, whole craft, re-root, undo and redo, save over its file), revert checks in `pause`.
4. Run: targeted tests, the scenarios above and the editor regressions, build sim (all targets) and godot, full `dotnet test` once.

## Report

See the end-of-task report: targeted tests 16 of 16 (`EditorTools393Tests`); `editor-tools` 42 s, all checks passed (grip point within 5.7e-14 px of the pointer, a 1.89 m move, the box inside the hall at all five far views and on the floor at the bottom ones, ten undo steps and the redo walk); `pause` passed with the craft reopened as "Plan393 Craft" over its own file with its flag, 8 stages and settings; `editor`, `editor-fixes`, `editor-gizmo` (`--resolution 1600x900`), `editor-staging` and `editor-actiongroups` passed.
