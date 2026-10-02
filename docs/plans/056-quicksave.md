# 056-quicksave.md — Quicksave on F5, quickload on F9

**Status:** DONE (squash-merged to `main` as `9d55821`; status line corrected in plan 063 — it was never updated from the approval stage). Depends on 055 (merged to `main` as `d5264aa`). Branch
`056-quicksave`, cut from `main` after 055.

## Goal

In flight, pressing F5 saves the game on the spot and pressing F9 puts the player back at that
moment, with no menus, no restart and no rebuilding the craft. A short on-screen message confirms each
one. The two developer shortcuts that sit on F5 and F9 today move to buttons in a new Debug section of
the Esc menu (`known-bugs.md`, "Quicksave / quickload on F5 / F9", user request 2026-09-26).

---

## Current state

- **F5** is `flight.dev_spawn_docking_pair` (`data/Settings/InputActionCatalog.cs:200`, polled in
  `DemoFreePlayHost.Update`, `DemoFreePlayHost.cs:789`).
- **F9** is `debug.toggle_com_markers` (`InputActionCatalog.cs:254`, polled in
  `PartVesselRenderer.UpdateDebugMarkerToggle`, `PartVesselRenderer.cs:226`).
- **Saving already works** from the Esc menu: `SettingsUI.OnSaveGame` (`SettingsUI.cs:214`) calls
  `session.PrepareWorldForSave` → `world.ToFlightSaveText` → `GameSaveService.WritePersistentSave`,
  then `WriteCameraState` and `UpdateSlotMetadata`. It writes to `WorldState.ActiveSaveSlot`,
  creating one when there is none.
- **Resuming already works** (051): `EditorLaunchHandoff.RequestResume(slot)` queues a resume intent;
  loading the world scene makes `DemoFreePlayHost.Start` rebuild vessels, clock and camera from the
  slot (`DemoFreePlayHost.cs:460–580`).
- There is **no on-screen message** facility: saving today reports only to the log.

---

## Solution

### 1. One save routine, two callers
Move the body of `SettingsUI.OnSaveGame` into one shared save routine that takes the target slot.
The Esc-menu Save button and F5 both call it, so the two can never drift apart. The routine returns
success or a reason, so callers can show it.

### 2. A dedicated quicksave slot
- F5 writes to one fixed slot, **"Quicksave"**, overwritten on every press. It does **not** write to
  the player's own active slot, so a quicksave never clobbers a deliberate save.
- The slot is an ordinary save slot, so it also shows in the start menu's load list. That is useful
  and costs nothing.
- The player's active slot is left as it was. A quickload must not silently switch "Save" in the Esc
  menu to the quicksave slot. Whether the current resume path changes `ActiveSaveSlot` is to be checked
  in Block 1; if it does, the quickload path restores it.

### 3. Quickload
F9 queues a resume from the quicksave slot and reloads the world scene: the same path as resuming
from the start menu, and the one 051 already tested. Nothing new is built for loading itself.

### 4. Where the keys work
- **Flight only** for both. Resume always enters flight (`WorldEntryIntent.CreateResume` fixes mode
  to Flight), so a quicksave taken at the space centre would load as something else. At the space
  centre and in the editor the keys do nothing.
- Both are ordinary remappable actions in the input catalogue (`flight.quicksave` = F5,
  `flight.quickload` = F9), shown in the key-binding settings like every other action.

### 5. Short on-screen message
A small, reusable flight message line: text that shows for about two seconds and fades. It is used for
"Quicksaved", "Quickloading…", "No quicksave yet" and a failed save. Other features can reuse it later.

### 6. Debug section in the Esc menu
- A "Debug" group in the Esc menu with two buttons: **Spawn docking pair** and **Toggle CoM markers**.
  They call the same code the keys call today.
- The two old actions are **removed** from the input catalogue, not moved to other keys (user
  instruction). Tests that name them are updated.
- Shown in flight only, like today's keys.

### Decisions to confirm at approval
- **No confirm on F9** (recommended). A confirm dialog defeats a quick key. The cost is an accidental
  press losing unsaved progress. The alternative is to require holding F9 for half a second.
- **No quicksave yet:** F9 shows "No quicksave yet" and does nothing.

### Not in scope
- Several rotating quicksaves or timestamped slots.
- Quicksave at the space centre or in the editor.
- Moving the other `debug.*` / `flight.dev_*` bindings into the Debug section. They are candidates
  for later, and are listed in the task doc so the next plan can pick them up.

---

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `data/Settings/InputActionCatalog.cs` | Modify | Add `flight.quicksave` (F5), `flight.quickload` (F9); remove the two debug actions |
| `tests/Periapsis.Data.Tests/InputActionCatalogTests.cs` | Modify | Track the catalogue change; no F-key clash |
| `unity/.../InputBindings.cs` | Modify | Accessors for the new actions; remove the old two |
| `unity/.../GameSaveService.cs` | Modify | Get-or-create the fixed quicksave slot |
| `unity/.../SaveGameRoutine.cs` (or on `DemoFreePlayHost`) | New | The one save routine, moved out of `SettingsUI` |
| `unity/.../SettingsUI.cs` | Modify | Save button calls the shared routine; Debug section with two buttons |
| `unity/.../DemoFreePlayHost.cs` | Modify | Poll F5/F9 in flight; drop the dev-pair key poll |
| `unity/.../PartVesselRenderer.cs` | Modify | Drop the F9 poll; expose the toggle for the button |
| `unity/.../FlightMessage.cs` | New | The short on-screen message line |
| `docs/plans/known-bugs.md` | Modify | Close the quicksave request |

## Implementation Order

1. Catalogue and bindings: add the two actions, remove the two debug ones, update the tests.
2. Extract the save routine; the Esc-menu Save button uses it. Behaviour unchanged (manual check).
3. Quicksave slot, F5, and the message line.
4. F9 quickload through the resume path, with the active slot kept. **User checks** save → fly →
   F9 → back at the saved moment.
5. Debug section in the Esc menu.
6. Docs.

## Verification

- Data suite green, including the catalogue tests. Sim suite green.
- In flight: F5 shows "Quicksaved"; fly on; F9 restores position, velocity, attitude, throttle, UT
  and the camera framing to the F5 moment (user).
- F9 with no quicksave shows "No quicksave yet" and nothing changes.
- The Esc-menu Save still writes the player's own slot, and after a quickload "Save" still targets
  that slot.
- The Debug buttons spawn the docking pair and toggle the CoM markers. F5 and F9 no longer do either.
- At the space centre and in the editor, F5 and F9 do nothing.

## Risk / Trade-offs

- **The resume path is only as good as 051's save coverage.** Anything the save does not capture
  (for example a deployed chute's state mid-descent) will not come back on F9. That is a save bug to
  record when seen, not a quickload bug.
- **The scene reload takes seconds**, not instant. Acceptable, and it keeps one tested load path.
- **An accidental F9 loses progress** since the last F5. Accepted if no confirm is chosen.
