# Plan 2009: drag and drop on the mods page

**Status:** built on `2009-mod-list-drag-drop`, not committed by the agent (see the report).

## Problem

Plan 2008 orders the external mods on the mods page with up and down arrows. Moving a row several places takes several
clicks, and the player cannot see where the row will land. Owner, 2026-11-24: the rows should also be draggable.

## Change

- **A grip per external row.** A six-dot grip (`ModOrderGrip`, `godot/Scripts/Boot/ModOrderDrag.cs`) sits at the start of each row,
  with a tooltip (`#PERI_menu_mods_drag_tip`, seven languages). Only the grip starts a drag, so the check box keeps its clicks.
  The arrows stay.
- **A drop target per row.** `ModOrderRow` (same file) is the row. A grip dragged over it asks the panel whether it may land above
  or below that row (the half of the row the pointer is in). The panel draws a 3 px accent line on that edge and refuses a drop that
  would change nothing (a grip dropped on its own gap).
- **Children forward their drops.** The check box and the buttons stop the mouse, so each child is given `SetDragForwarding` to the
  row's drop handlers (the pattern `StagingDragSource` uses).
- **One move path.** `ModLoadOrder.MoveToSlot` (`data/Content/ModLoadOrder.cs`) takes a row out and puts it into a gap of the list
  (0 above the first row, Count below the last). The arrows move to the gap above the previous row or below the next one; a drop
  moves to the gap the pointer is in. Both call `ModListPanel.MoveToSlot`, which raises `OrderChanged`, so the page saves the order
  and offers the restart exactly as for an arrow. The resolver (dependencies, held rows) applies when the order is read back, as
  before.
- **Stock and bundled rows** are not in the list, so they have no grip and cannot be dragged.

## Outcome

Pure part (quick tier, `tests/Periapsis.Data.Tests/ModLoadOrderTests.cs`): six new tests for the gap move and the no-op gaps.
Data passes 1377 (1371 before), with the other suites unchanged.

Harness (`-harness modlist -modorder`, `-mods ModAlpha,ModBeta,ModGamma`): the reset state is A, B, G. The check then:

1. Presses the grip of ModGamma with a real press and motion over ModAlpha's row. The engine asks the grip for its data (`DragsStarted`
   +1) and the hover reaches the row (a line shows on it).
2. Moves the pointer to an empty spot and releases. Nothing lands: the order and the saved key are unchanged.
3. Calls ModAlpha's `_CanDropData` with a position in its upper half (accepted, the line on the top edge), and ModGamma's own gap
   (refused, no line).
4. Calls ModAlpha's `_DropData`. The order becomes G, A, B, the key is saved, the restart is offered, and the arrows follow the new order.

Result: `passed: true`, exit 0. Screenshot `modlist-drag.png` (taken a frame after the line is set) shows the accent line on the
top edge of ModAlpha's row, above the check box; the grips and the arrows are where they were.
The default `-harness modlist` run also passes (layout checks unchanged by the grip).

Builds: `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors. `Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
Quick tier: three `Passed!` lines (ModHost.Native 426 passed, 7 skipped; Data 1377; Sim 6210 passed, 1 skipped).

**Limits, stated plainly:**

- In a harness run the window is off-screen. During a real drag, Godot takes the drop position from the OS cursor, not from the
  injected pointer. So a top or bottom decision made during a harness drag is wrong (it always reads as the lower half). The hover
  target is right, which is why step 1 checks only that the drag reaches the row. The edge and the drop are checked through the
  handlers, as the staging and inventory checks do. The harness moves no OS cursor, so the owner's pointer is not touched.
- The forwarded position a child passes on is correct for a player's pointer (the child's own position is added to it), but no
  check proves that in a live window. This needs a play-through by the owner: a drag over the check box, the lower half of a row, and
  over a grip.
- A harness drag needs `Relative` set on each motion event. Without it the engine never starts the drag (found while building the check).

## Not in scope

Dragging several rows at once; a drag that scrolls the list; order changes applying without a restart (plan 2008's rule stays).
