# 745 - Hovering a seat in the editor's crew window lights its part on the craft

**Status:** implemented. Owner request 2026-10-29 (approved).

## Problem

The crew window lists every crewed part ("Mk1 Crew Cabin (2 seats)") with a button per seat. With several crewed parts, or symmetry copies of one, the player cannot tell which part on the craft a row belongs to.

## Change

- `Ui/EditorCrewWindow` raises `PartHovered(int partIndex)` (the draft index, -1 = none) from the mouse-entered and mouse-exited events of each seat button and of the part's group title (a label, set to `MouseFilter.Pass` so it gets the pointer). It also raises -1 when the list is rebuilt, the pick list opens/closes, or the window closes or toggles, so a freed row cannot leave a light on.
- `Editor/VesselEditor` wires it to `EditorScene.SetHighlight`, the light the staging column's chips and headers already use (no new look). The index is the one part whose seat it is: a symmetry copy has its own row, so only that copy lights.
- Cost: one `SetHighlight` per enter/exit event; nothing per frame.

## Evidence

`-harness editor-staging` (`EditorCheck.Staging.cs`, crew checks): real pointer motion over the pod's seat button, the cabin's seat button, and both group titles asserts `Scene.Highlighted == [that part]` (indices 0 and 12), and that moving off clears it (4 rounds). Picture `editor-crew-seat-hover.png`. The crew panel covers the craft at this window size, so the light itself is seen in the staging pictures (same call), not in this one.
