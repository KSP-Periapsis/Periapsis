# 707 - UI fixes: Mm/Gm distances, staging drop line, dropdown style, load-game time

**Status:** DONE (2026-10-28).
**Fixes:** known-bugs entries "UI: large distances read as long km numbers", "Staging: no drop line above the top stage while dragging", "Staging: the body and atmosphere dropdowns do not match the UI style", "Load game: the preview's time is cut off" (all deleted from the list).

## Causes and changes
1. **Distances.** `HudText.FormatDistance` stopped at km. It now reads "21.78 Mm" from 10,000 km and "12.35 Gm" from 10,000 Mm (thresholds on the rounded value). Every caller of the one formatter changes together. Test: `SolarTime327Tests.Distance_uses_Mm_from_10000_km_and_Gm_from_10000_Mm_plan707`.
2. **Drop line.** The line sits in the gap above a card, outside the scroll area for the top card, so it was clipped. The top card now draws it on its own top edge. While reading the geometry it turned out `EditorStagingColumn.InsertionSide` had the direction inverted (raw stage numbers rise down the column, so a stage from a higher number moves up and lands above the card); fixed, with the plan 494 harness check updated. A part chip over a card (a join) now also tints the whole box, distinct from the line.
3. **Dropdowns.** `UiKit.BuildTheme` styles `OptionButton` (the button looks) and `PopupMenu` (opaque window fill, accent hover row), so every dropdown changes together, not only the staging ones.
4. **Load game.** The save point text is two lines (name and vessel count, then the time) and the start menu is 640 px wide (was 560).

## Harness
`-harness editor-staging` gains `editor-staging-top-line.png`, `-join-highlight.png`, `-dropdown-open.png` and checks; `-harness boot` shows `boot-load.png`.
