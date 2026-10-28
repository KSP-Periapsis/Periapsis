# 720 - node menu without Execute

Owner, 2026-10-28: the original had no Execute in the node click menu, so the menu is Warp, Edit, Delete only, at least for now.

- `NodeContextMenu`: Execute entry, its button and `ExecuteChosen` event removed; `MapView` no longer wires it.
- `DemoFreePlaySession.ExecuteSelectedManoeuvre` stays (a sim test uses it; the frozen Unity head calls it). No other Godot UI calls it.
- Harness `-harness map` (`PERIAPSIS_MAP_PHASE=nodemenu`) never checked Execute; its doc comment is updated.
