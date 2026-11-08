# 1582: Tracking station, clear all debris

Owner, 2026-11-08: a "clear all debris" action in the tracking station.

## Design

- One compact control (trash icon with a tooltip, `UiKit.GlyphButton` + `DrawTrash`) in the heading row of the Vessels list.
- It opens a `ConfirmDialog` that says how many vessels will go ("3 debris vessels will be removed from the game. Vessels with crew or a command part are kept."). With none to clear the station shows a notice instead of a dialog.
- Selection rule (`DemoFreePlaySession.DebrisToClear`): a craft (`VesselKind.Craft`) typed Debris, not a stranded rescue vessel, that Terminate offers (`TrackingStationRules.Terminate`), with nobody aboard and no command part (`CommandModuleData.HasCommandModule`). A part the catalogue does not know counts as a possible command part (vessel kept). When the catalogue models no command part at all (a toy catalogue) the type and the crew decide. Released cradles and jettisoned objects are never a command part (same rule as `LacksCommandAndCrew`).
- Removal (`DemoFreePlaySession.ClearDebris`): one `RemoveVessel(index, Terminate)` per selected vessel, each found again by its pid because a removal can reorder the first slots. That is the single-vessel Terminate path, so per-index caches, the target, the contracts hooks, the vessel-log message and the recent-removal record behave as for a manual terminate; an alarm that named a cleared vessel reads "the vessel is gone" as it does after a manual terminate. The controller then autosaves and refreshes the list.
- Strings (7 languages): `#PERI_ts_clear_debris`, `#PERI_ts_clear_debris_tip`, `#PERI_sim_ts_clear_title`, `_text`, `_none`, `_done`.

## Outcome

- `TrackingClearDebrisTests` (3 tests): only crewless debris is selected and removed (a ship, and debris with crew, stay; a second press finds nothing); a Debris vessel with a command part is kept; an alarm on a cleared vessel reads gone.
- `-harness tracking` (new block before step O): three lone-tank debris pieces plus a debris-typed Kerbal X; the confirm names 3; confirming removes exactly 3, the pod vessel stays, no failures. Pictures `tracking-clear-debris-button-1152x648.png`, `tracking-clear-debris-confirm-1152x648.png`.
- Known: each removal posts its own "terminated" message in the vessel log (one per piece), as a manual terminate does.
