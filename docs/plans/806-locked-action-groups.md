# Plan 806: locked action groups say so

**Bug (owner, 2026-10-31):** in a career game with the hangar or assembly building at level 1, the editor's action groups mode showed nothing: plan 417 refused the mode with a passing note.

## Change

- `FacilityLimitRules.ActionGroupRefusal(levels, facility, group)` (and `DemoFreePlaySession.ActionGroupRefusal`): level 1 locks every group, level 2 opens the basic groups and keeps Custom 01 to 10 locked, level 3 opens all. The message reads "...: upgrade the <building> (it is at level N)." No levels (sandbox) never refuses. The install's localization has no lock string (only the feature labels "Basic/Custom Action Groups Available"), so the text is our own.
- The mode always opens. `EditorActionGroupsPanel` shows a red lock banner under the heading for the selected group when the gate refuses it, and refuses Toggle and RemoveRow for it (the group buttons still select, so a locked group can be looked at and says why).

## Check

`-harness editor-actiongroups` step 1b (real `FacilityLevels` and limits table): level 1 basic and custom locked with the upgrade message; level 2 basic open, custom locked with message; level 3 both open, no message; no gate (sandbox) open. Unit test `Action_groups_lock_by_building_level_with_an_upgrade_message` in `Facilities417Tests`.
