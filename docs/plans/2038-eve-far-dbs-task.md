# 2038 task doc: EVE name check, FAR editor count, DBS uGUI layout

Plan: `docs/plans/2038-eve-far-dbs.md`. Branch `2038-eve-far-dbs`, not pushed, not merged.

## Done

- [x] Item 1: the "Invalid Name!" label is the mod's own check (`Utils.GUIHelper.DrawObjectSelector`, IL read); no host change. `-mods-eve-config`
  passed (`hub-eve-after.png` shows the label).
- [x] Item 2: harness `WindowsOf` counts a deeper-namespace window (`godot/Scripts/Harness/Editor/EditorCheck.ModScenes.cs`). `-mods-button-lifecycle`
  passed; FAR editor `windows` 1, 2, 1, `reached` true.
- [x] Builds: `dotnet build Periapsis.sln --no-incremental` 0 warnings, 0 errors; `godot/Periapsis.Godot.csproj --no-incremental` 0 warnings, 0 errors.
- [x] Modhost canvas tests: `CanvasLayoutTests|CanvasUiTests|ModBundleTests|GuiLayoutSizingTests` 28 passed, 7 skipped, 0 failed.

## Not done

- [ ] Item 3 (DBS layout): not fixed. Three attempts regressed DBS (content 405 in a 320 window, labels past the edge); all reverted. Baseline DBS is 310
  wide with no uGUI problems. Needs a probe of the DBS prefab rows first.
- [ ] Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): not run (machine load; the full native suite was killed after 30+ min).
- [ ] Full native modhost suite: not counted (killed).
- [ ] Owner check: does the original game show "Invalid Name!" next to an unchanged `Kerbin-clouds1`?

## Open

- [ ] Vertical groups' force-expanded rows (not changed; `CanvasUiTests` pins the current heights).
