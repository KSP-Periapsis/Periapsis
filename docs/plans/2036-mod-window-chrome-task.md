# Plan 2036 task doc: mod window chrome

Plan: `2036-mod-window-chrome.md`. Branch `2036-mod-window-chrome` (from `experimental-native-modssupport`).

## Tasks (done)

1. Canvas windows: title empty (root name is not a title); owner `Canvas:<root>` is the identity used by checks.
2. Close X on every mod window (head layer draws and hit-tests it); presses the window's rail button, or hides a window that has none.
3. Reserved head panels (`ModReservedHud`): top bar, space centre card, staging panel, flight stage stack. A mod window covering one is moved on every pass
   until the player moves it; no clear place gives the least-overlap place.
4. Title strip rule: a button or toggle may start in the strip beside the title; it fails when it covers the title text or starts above the strip.
5. Diagnose the DBS close X (`closeXDecision`, `closeXPressNote`, `closeXButtonsBefore/After` in the harness report); fix the harness press box.

## Acceptance (met)

- Harness: `modwindow`, `editor-part-mods -mods-scene-toolbar`, `-mods-ugui-panels`, `-mods-button-lifecycle` all pass.
- `Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings.
- Quick tier: three `Passed!` lines, 0 failed.

## Open (see plan Outcome)

- KER's COMPACT toggle sits under the head's close X at its right edge.
- KER's window overlaps the staging panel's corner when no clear place exists on the screen.
