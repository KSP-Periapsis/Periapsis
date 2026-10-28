# Plan 724 - Load list: mode tag inside its box, rows aligned

**Problem (owner, 2026-10-28).** In the Load Game list the mode text ("[Career]") sat outside the name button's box, and the rows' boxes were different widths. Cause: plan 713 made the tag its own label *beside* the name button. The row has a fixed width, the tag was as wide as its own text, so the name button took what was left: "[Sandbox]" (73 px) gave a narrower button than "[Career]" (59 px), and the tag column started at x 458, 466 or 472 depending on the mode (1152x648).

**Change.** `StartMenu.RefreshGameList`: the tag label is a child of the name button, anchored to its right edge (right-aligned, width of the widest mode name measured with the font), and the button's styleboxes get a right content margin that reserves that column, so a long name still ends in an ellipsis before the tag. Every row's button, tag and delete button now start and end at the same x.

**Check.** New scenario `-harness loadlist` (`LoadListCheck`): five games (sandbox, science, career, long and short names); fails when the tag is not a child of its name button, its text leaves the box, the label is wider than it is, or a column (name button x, tag box x, delete x, tag text right edge) differs between rows. `-harness modes` follows the tag into the button.

**Outcome.** Before at 1152x648 and 1600x900: three column-x failures (tag box x 458 / 466 / 472). After at 1152x648, 1280x720 and 1600x900: passes. Pictures: `loadlist.png` from each run.
