# 920 Shift-copy of a loose part copies that part only

## Problem

Owner, 2026-11-01: in the editor, Shift-click on a part of a loose (ghost) assembly copied the whole assembly (plan 633 walks up to the top of a loose assembly for every pick, copies included).

## Change

`EditorPlacementController.PickOff(duplicate: true)` on a part that is not connected to the root now copies that one part (no walk-up, no branch). A plain pick of a loose part still takes the whole assembly (plan 633). A copy of an attached part keeps copying the part with the branch beneath it, which is what the original's copy does (unchanged).

## Check

`-harness editor-fixes` (also `-mounts-only 1`), `AddLooseCopySingleScript`: a cockpit with two tanks stacked under it, the upper tank lifted with its branch and put down free (a loose branch of two tanks, 3 parts); Shift-copy of the lower tank and put down: 3 parts before, 4 after (the branch walk-up would give 5).
