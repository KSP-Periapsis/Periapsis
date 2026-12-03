# 2139-kis-drop-into-inventory.md — A KIS item released over a crew inventory window no longer drops into the world

**Status:** PARTLY DONE (2026-12-02). The world drop is fixed. Click-to-place onto a slot and the in-hand state after release are open (see below).
**Branch:** `2139-kis-drop-into-inventory`
**From:** owner report on plans 2137 and 2138 (KIS electric screwdriver, small item).

## Problem

Owner, in the flight scene: a KIS item held in the hand is released over an open crew inventory window and drops into the world instead of
going into the crew's inventory. Two forms:

- Press-drag-release onto the crew window: the item goes into the world (drag path).
- Click to pick up, move over the window, click to place: the item goes into the world (click path). Same from the ground.

## Cause

`modhost/Stubs/UnityEngine.IMGUIModule/GuiRecorder.cs`. `BeginPass` set the ambient event's `mousePosition` to (-1, -1) for an input pass, and nothing
restored it afterwards. KIS's over-window test (`KISAddonPickup.hoverInventoryGui`) runs from `Update`, outside a GUI pass, and reads
`Event.current.mousePosition`. It read (-1, -1), judged the pointer not over a window, and the release became a world drop.

A probe that forced `Event.current` to the pointer before the same call returned True, which confirmed the cause.

## Fix

- `GuiRecorder.PublishPointer(x, y)` stores the head's pointer and, between passes, makes `Event.current` the ambient event carrying it.
- `EndPass` restores the ambient event's position to the pointer after every pass (`_inPass` flag).
- `modhost/Runtime/NativeModuleProvider.Input.cs` `PublishPointer` calls `GuiRecorder.PublishPointer` each frame.
- Second part (this round): `ExternalKeyState.PressedMouseButtons` carries the physical buttons. `ExternalInputForwarder` sets it; the provider builds the
  mods' `Input.GetMouseButtonDown/Up` edges from it (`PressedButtonsOf`, `ApplyButtonEdges`) instead of the world mask. The world mask stays in
  `MouseButtons` for the head's own world rules. A press over a window now reaches every mod's Update, as in the engine.

The host does not add a per-mod port: the stub gives every mod the engine's behaviour.

## Test

`modhost/Tests/GuiPointerBetweenPassesTests.cs`:

- An input pass resets the windows' event (the negative control: the reset is what the controls see), and the pointer is back in `Event.current` after the
  pass. Negative control run: with the restore line removed, this test fails (`Assert.Equal` on the position). Restored afterwards.
- A later publish is what a hover read sees.

Targeted run: `dotnet test modhost/Tests` filtered to `GuiPointerBetweenPassesTests` and `GuiEventPassTests`: 6 passed.

`modhost/Tests/MouseEdgesOverWindowTests.cs` (second part): a press and release over a window reach `Input.GetMouseButtonDown/Up` through
`PressedButtonsOf` and `ApplyButtonEdges`. Negative control run: with `PressedButtonsOf` returning only the world mask, the first test fails
(`Failed: 1, Passed: 1`); restored. The second test documents the world-mask-only state (no edge).

## Harness

`godot/Scripts/Harness/Flight/KisDropCheck.cs`, scenario `kis-drop` (`-kis-sequence click|drag`, `-kis-item`). The release target is the destination
window's first slot (the person's inventory is empty), not the window's centre. A release on the window centre is blank window area, which KIS treats as a miss
and returns the item to its origin.

Results (KIS_electricScrewdriver, EVA inventory 2x4 slots, container 3x3 slots):

| Run | Release | hover over a KIS window | Container after release | Person after release | Vessels (before 2) |
|---|---|---|---|---|---|
| click6, before fix | window centre (855,420) | False | slot 1 gone | empty | **3** (world drop) |
| click7, after fix | window centre (855,420) | True | slot 1 back | empty | 2 |
| drag7, after fix | window centre (855,420) | True | slot 1 back | empty | 2 |
| click8, after fix | person slot 0 (910,345) | True | slot 1 back | empty | 2 |
| drag8, after fix | person slot 0 (910,345) | True | slot 1 gone | **KIS_electricScrewdriver in slot 0** | 2 |

Screenshots: `C:\tmp\w2139-run\click6\`, `click7\`, `click8\`, `drag8\` (1-windows, 2-before-place, 3-after-release PNG).

## Open

1. **Click-to-place onto a free crew slot: open.** Chain measured in the `kis-drop -kis-sequence click` runs c23 to c25 (`guiPressLog`, and the
   IL read by reflection in the same runs). Stock KIS logic, with host values that match Unity's semantics as far as measured:
   - Pick: the press on the container's slot runs `ModuleKISInventory.GuiHandleUsedSlot`'s `MouseDown` branch, which calls
     `KISAddonPickup.Pickup(KIS_Item)`: `draggedPart` = the item's part prefab, `draggedItem` = the item, then `HandlePickup`. `part in hand set`.
   - The pick's release, over the same window, is read by `KISAddonPickup.Update` (`draggedPart` set and `Input.GetMouseButtonUp(0)`).
     `KISAddonCursor.partClickedFrame` is set only by a world-part click (`Mouse.HoveredPart`), so the one-frame postponement does not apply to a window
     pick, and `OnDragReleased` runs.
   - `OnDragReleased`: `hoverInventoryGui()` is true (the host's ambient `Event.current.mousePosition` is inside the open window's rect), so it calls
     `StartCoroutine(WaitAndStopDrag)` and returns.
   - `WaitAndStopDrag` waits one fixed update and clears `draggedPart`, with no condition in its IL.
   - The placing press (window 7123819) then sees `part in hand none`, and the placing release cannot reach `GuiHandleEmptySlot` (which needs a MouseUp
     with button 0, the slot's rect and `draggedPart` set). In c23 the item stays in hand, is not placed, and is not dropped in the world.
   - Open: whether stock KIS is meant to support click-pick then click-place over a window. The chain above would clear `draggedPart` the same way in
     stock if `hoverInventoryGui()` is true in `Update`, and the host reads the pointer as Unity does (outside a GUI pass `Event.current` is the last
     published pointer, not a reset value). Not yet measured: a run of the original game. Awaiting the owner's word on whether click-then-click works there.
   - Not explained: where the owner's "click-to-place drops the item into the world" comes from. It is not reproduced in the harness's click run.

2. **`draggedItem` after a drag release.** It stays set with `draggedPart` cleared. The writers of `draggedItem` in the whole KIS assembly are
   `OnVesselChange`, `Pickup(Part)`, `Pickup(KIS_Item)`, `Drop(Part, KIS_Item)`, `OnPointerAction`, `CreateDrop`, `MoveAttach` and `CreateAttach`. None runs on
   a window put, and nothing draws or acts on `draggedItem` while `draggedPart` is null. Settled as stock behaviour, not a bug of this plan.

3. **Press over a window item also starting a world pick-up: not reproduced in the harness.** While the press is held over the crew window the readout reads
   `grab mode False`, `cursor mode Nothing`, `pointer running False` (drag8 `hoverWhileHeld`); the pick-up is the window's own GUI drag. No world grab, no
   vessel change. With the raw mask, KIS's Update now also sees such a press, and KIS's own over-window check (fixed in the first commit) decides whether a
   world pick-up starts. The harness has not yet run a world pick-up attempt over a window to confirm it does not start.

4. **Refused case (drill, volume rule).** Not run. The container1 item (`KIS_Container1`, 550 L) could not be put into the flight container by the harness
   setup (the host refuses it, which is the volume rule working), so the scenario reports no slot. A large item that fits the container but not the crew
   inventory is needed to test the refusal path.

## Verification

This commit changes no game behaviour: it keeps the KIS IL reader (`KisFlightIl`, opt-in, `modhost/Tests/KisIlReaderTests.cs`) and drops the harness's IL dumps.
Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1395 passed, ModHost.Native 649 passed (8 skipped), Sim 6342 passed (1 skipped), 0 failed.
`KisIlReaderTests`: passes; negative control (expected text changed) fails, then restored. `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
