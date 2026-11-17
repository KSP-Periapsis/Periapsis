# Plan 1731 task: mods menu select all and select none

Companion to `1731-mods-menu-select-all.md`.

## Files

1. `data/Content/ModSet.cs`: `NoneOf` (empty set) next to `AllOf`.
2. `tests/Periapsis.Data.Tests/ModSetTests.cs`: one test for the select-all and select-none sets.
3. `godot/Scripts/Boot/ModListPanel.cs`: `BuildBar()` (toolbar with two `UiKit.GlyphButton`s, added in `Show`), `SelectAll`, `SelectNone`, `SetAll`, and the `SelectAllButton` / `SelectNoneButton` properties for the harness.
4. `godot/Scripts/Ui/UiKit.cs`: `DrawSelectAll`, `DrawSelectNone` (plus a private `DrawCheckBox` outline).
5. `data/Strings/{de-de,en-us,es-es,fr-fr,pt-br,ru,zh-cn}.cfg`: `#PERI_menu_mods_select_all_tip`, `#PERI_menu_mods_select_none_tip` after `#PERI_menu_mods_open_folder_tip`.

## Rules followed

- Only `SetAll` changes boxes; it sets `_syncing` so the per-box `Toggled` handler does not fire N times, then raises `SelectionChanged` once.
- No new file, so no licence header is needed.
- Glyphs and strings go through the kit and the string table; no colours or sizes are hard-coded in the panel.

## Check

- `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: two `Passed!` lines.
- Build `godot/Periapsis.Godot.csproj` and `Periapsis.sln` with zero new warnings.
- Harness `start` scenario with the mods page open; screenshot shows the two icons above the list.
