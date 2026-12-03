# 2165: Community Category Kit filter icons are readable on the part list's dark buttons

**Status:** on branch `2165-cck-extra-filter-icons` (from `origin/main` at `76995357`).
**Fixes:** the owner's report of 2026-12-03 (career save, all mods): the editor's category buttons for Near Future Launch Vehicles and SCANsat show no icon.

## Problem

Of the filters Community Category Kit (CCK) adds to the editor (plan 2158), the owner saw icons on its own categories (Containers, Life Support, Rovers,
Lights) but none on the Near Future Launch Vehicles and SCANsat buttons.

## Cause

Not the host's data path. The patched `CCKExtraFilterConfig` nodes reach CCK intact, `GameDatabase.GetTexture` finds both `.png` files (a texture does not care
that the NFLV one sits in a folder named `Patches`), and `NativeModuleProvider.PartFilters()` published five pictures, one per filter (keys
`external-texture:1` to `5`, each with pixels).

The pictures are drawn, but dark on dark. A mod makes its **normal** icon dark and its **selected** icon light, for the original's light button face
(measured, alpha-weighted mean of the drawn pixels, 0 to 255: CCK Containers 36 normal and 224 selected; NFLV 40 and 254; SCANsat 31 and 156). The head draws
the normal icon on its dark icon-bar button, so a dark icon of 36 of 255 grey on a dark tile is close to invisible: NFLV's thin 200 px text most, SCANsat's
globe likewise, CCK's own 32 px outline icons a little less. Kerbal Attachment System's and KIS's normal icons are light (219, 226), which is why they were
fine. A screenshot of the harness run before the change (`-mods-category-filters`) shows the NFLV button with a faint "NFLV" and the Containers button as a dark
smudge, while the harness check `DrawsPicture` passed (a texture was set, not that it could be seen).

## Change

`modhost/Runtime/NativeModuleProvider.cs`: `ReadablePicture(normal, selected)` picks the picture a filter's button draws. It keeps the normal icon, unless
that one is dark (mean brightness under 0.45) and the selected one is lighter by more than 0.2, then it hands the head the selected one (our selected state is
the button's own look). It reads the pixels, names no mod, and also lifts CCK's own Containers, Life Support, Rovers and Lights icons. Other extra-filter
categories of the standard mod list (KAS, KIS) have light normal icons and are unchanged: five filters, all readable.

## Tests

`modhost/Tests/EditorShipTests.cs`, `A_category_kit_filter_reaches_the_head_with_its_parts_and_picture` (extended): every published filter picture has a mean
brightness over 0.45 (the normal icons read about 0.14 to 0.17, so the test fails without the change).

## Outcome

- Targeted test: the assertions of the test pass; the run ends in the corpus guard's "mod corpus was changed during this run" on settings files written by
  another process into the modded install (`MechJeb2`, `KerbalEngineer`, `SCANsat` settings), not by the test (it copies only CCK).
- Harness `-harness editor-part-mods -mods-category-filters 1 -mods CommunityCategoryKit,KIS,KAS,SCANsat,NearFutureLaunchVehicles`: 0 failures, five buttons
  with a picture; the Containers and NFLV buttons are now light on the dark tile in `editor-category-filter.png`.
- Not changed: which parts land in which category.
