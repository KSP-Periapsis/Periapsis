# Plan 1731: mods menu select all and select none

**Status:** done (on branch `1731-mods-menu-select-all`, squash-merged into `experimental-native-modssupport`). **Owner request, 2026-11-16:** in the mods menu (the start menu's mods page, where the player ticks the mods to load), add "select all" and "select none".

## Problem

The mods page lists every installed mod folder as a check box. With many mods installed, ticking or unticking them one by one is slow. The page has no way to tick all or clear all.

## Decision

- Two compact icon buttons sit in a toolbar above the list (`ModListPanel`, the list of the mods page): a check box with a tick (select all) and an empty check box (select none). They use `UiKit.GlyphButton`, so each is an icon with a tooltip (AGENTS.md: compact controls use an icon, not a word). The glyphs are `UiKit.DrawSelectAll` and `UiKit.DrawSelectNone`.
- The tooltips are the strings `#PERI_menu_mods_select_all_tip` and `#PERI_menu_mods_select_none_tip`, translated in all seven UI languages (`data/Strings/*.cfg`).
- Selecting changes the check boxes exactly as clicking each would. `ModListPanel.SelectAll` and `SelectNone` set the boxes with the sync flag on and raise `SelectionChanged` once when something changed. The mods page's note and its restart button (`UpdateModsNote`) follow that event as they do for a click. Nothing applies or restarts by itself: the existing restart button and the New Game choice keep their semantics.
- The selection sets are the data-layer `ModSet.AllOf(installed)` and the new `ModSet.NoneOf`. Stock folders (`Squad`, `SquadExpansion`) are never mods and stay on in both.

## Acceptance

- Unit test `ModSetTests.Select_all_and_select_none_are_the_installed_mods_and_no_mod` (quick tier): all = the installed mod folders without stock folders, none = empty and still includes the stock folders.
- Harness screenshot of the mods page with the toolbar visible (`C:\tmp\p1731-shot\`).
- `dotnet build` of the godot head and `Periapsis.sln` with no new warnings. Quick tier: two `Passed!` lines.

## Out of scope

The in-game mods view (`ModChoiceDialog`) is not changed; it has no list.
