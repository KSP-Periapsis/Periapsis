# 1717 task - Alt-pick moves the whole craft

Plan: `1717-editor-alt-drag-moves-craft.md`. Branch `1717-editor-alt-drag-moves-craft`, from `origin/main`. GitHub issue #11.

1. [x] Decide the modifier: Alt (Shift is the copy). Record it in the plan.
2. [x] Check Alt's existing editor uses (surface snap while placing, fairing fine step): neither is a pick, nothing moved.
3. [x] Pure click rule `EditorPickRule.ClickPick` in `sim/Craft/EditorPickRule.cs`.
4. [x] `IdleClick(shift, alt)` uses the rule; `PickOff(duplicate, wholeCraft)` takes the root's path for a connected part under Alt.
5. [x] Help text: the editor has no key list, nothing to add (no string in seven languages).
6. [x] Tests: `EditorPickRuleTests` (9 facts); quick tier two `Passed!` lines.
7. [x] Harness `editor-tools` step `AddToolsAltPick`; `editor-gizmo` at 1600x900 passes.
8. [x] `docs/00-project-plan.md` entry; `godot/README.md` row for `editor-tools`.
9. [ ] Squash-merge into `main` from a fresh worktree on `origin/main`, push, then merge `origin/main` into `experimental-native-modssupport` and push.
