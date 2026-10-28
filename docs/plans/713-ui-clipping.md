# Plan 713 - UI clipping: Load list mode tag, editor top bar at 1152x648

**Problem.** (1) The Load list put the mode tag in the button text, so a long game name clipped it ("[Sa..."). (2) The editor's top bar overflowed the 1152x648 window by 8.5 px per side (`-harness career-ui` failed there; found in plan 702).

**Change.** (1) `StartMenu.RefreshGameList`: the name button ellipsizes alone; the mode tag is a separate `ModeTag_<slug>` label beside it, never shrunk. (2) `EditorTopBar`: the ship-name field gives up width (down to 60 px) when the bar's minimum width exceeds the window, and grows back when there is room.

**Outcome.** `-harness career-ui` passes at 1152x648 and 1280x720 (before: fails at 1152x648, x -8.5 to 1160.5). `-harness modes` checks the tag stays whole beside a long name.
