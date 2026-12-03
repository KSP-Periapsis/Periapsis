# Task 2043: mod window stacking (task doc)

Plan: `2043-mod-window-stacking.md`. Branch `2043-mod-window-stacking` from `origin/experimental-native-modssupport` (3000dd7b).

Steps taken:

1. Baseline: built the untouched tree (0 warnings) and ran `editor-part-mods -mods-menu-tab` (`before-menu`). It failed on two checks that match the stacking symptom: MechJeb's E and C title buttons covered the title, and the menu's entries were covered by the windows drawn in front of it.
2. `WindowSpot` in `GuiRecorder` and the canvas call in `CanvasUiRecorder`: host-moved windows avoid the other mod windows (soft), then fall back to the panel rule.
3. Title centring and avoidance in `ExternalGuiLayer` (`TitleLeft`, used by the draw and by `TitleBox`).
4. Stacking and z-order check in `EditorCheck.MechJebTab.cs` (`CheckModWindowStacking`), run before any window is closed.
5. Closing the other MechJeb windows through their close X before the entry pick (`CloseModWindowsExceptMenu`), one press each. No window moved.
6. Run `run7-menu` found the real stacking cause: the draw-time rail clamp (`KeptOnScreen`) moved KER's DisplayStack from x 768 to 735, onto the menu. Fix: the tool rail is a reserved head panel (`Hud.cs`).
7. Runs `run8-*` pass (menu, toolbar, lifecycle; modwindow failures empty). Build 0 warnings. Quick tier and `WindowPlacementTests` pass.

Checks to re-run after a change to placement:

- `-mods-menu-tab`: `stackingProblems` empty; `zOrderPanels` below the layer.
- `-mods-scene-toolbar`, `-mods-button-lifecycle`, `-harness modwindow`: all pass.
- `Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings.
- Quick tier plus `FullyQualifiedName~WindowPlacementTests`.
