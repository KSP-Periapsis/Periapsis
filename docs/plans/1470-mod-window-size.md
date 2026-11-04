# 1470 - Mod window scales with the screen

Owner request (2026-11-04): the mods window is small and can hold a lot of lines; make it larger on larger screens.

## What changed

- The mods page of the start menu (`StartMenu.ApplyModsSize`) widens its column to half the viewport (never below `UiTheme.MenuWidth`) and lets the mod list grow to most of the viewport height
  (88 % of it less 380 px for the title, note and buttons, so the margins and the 20 px version strip stay clear). Other pages keep the menu width. It follows the window size (`Viewport.SizeChanged`).
- `ModListPanel.SetHeightCap` sizes the scroll area: every row when they fit under the cap, a scroll beyond it, never below the old 2 to 7 rows (small screens are unchanged).
- `UiKit.ViewportShare(viewport, fraction, minimum, reserved)` is the shared "size by viewport fraction" helper.
- `ModChoiceDialog` lists text lines, not mods, and keeps its size.
- Harness: `-harness modlist -mod-filler N` adds N mod folders, records column and list sizes, checks the page lies inside the window clear of the version strip, and ends after the mods page.

## Outcome

| Window (logical) | List area before | After | Column before | After |
|---|---|---|---|---|
| 1280x720 | 7 rows, 213 px | 254 px | 640 | 640 |
| 1924x1175 (2560x1440 request, capped by the display) | 213 px | 654 px | 640 | 962 |

Page rect at 1280x720: y 112 to 608; at 1924x1175: y 139 to 1035 (version strip from 1155). `modlist` (no filler) and `version` pass; quick tier: 1191 Data, 5494 Sim passed.
